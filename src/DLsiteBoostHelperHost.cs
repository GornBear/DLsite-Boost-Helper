// DLsite-Boost-Helper - Native Messaging Host
// Copyright (C) 2026 GornBear
// SPDX-License-Identifier: GPL-3.0-or-later
//
// Chrome 只會在擴充功能呼叫 runtime.connectNative() 時啟動本程式，
// 本程式再啟動 sing-box (VMess 用戶端) 提供本機 SOCKS5 代理。
// 擴充功能斷線 (關閉所有 DLsite／Ci-en 分頁 / 關閉 Chrome) 時，stdin 收到 EOF，
// 本程式會結束 sing-box 並退出；sing-box 也被放進 Job Object，
// 即使本程式意外被終止，sing-box 也會一併被系統結束，不會殘留在背景。
//
// 直接雙擊本程式 = 安裝 / 解除安裝介面 (在 HKCU 註冊 Chrome Native Messaging Host)。
// 命令列：DLsiteBoostHelperHost.exe /install | /uninstall [/quiet]
//
// 以 .NET Framework 4 內建的 csc.exe 編譯 (C# 5 語法)：見 build.ps1

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DLsiteBoostHelper
{
    class NodeInfo
    {
        public string Name;
        public string Server;
        public int Port;
        public string Uuid;
        public string Security = "auto";
        public int AlterId = 0;
    }

    class ProxySettings
    {
        public List<NodeInfo> Nodes = new List<NodeInfo>();
        public List<string> Rules = new List<string>();
        public string Source;
        public string Error;   // 讀不到 DLBooster 節點時的原因
    }

    static class Host
    {
        static readonly object OutLock = new object();
        static readonly object CoreLock = new object();
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public const string Version = "1.0.1";
        public const string HostName = "com.dlsite_boost_helper.host";
        public const string ExtensionId = "ebfnfkbnbpfjikeifimfppicappianme";
        const string RegPath = @"Software\Google\Chrome\NativeMessagingHosts\" + HostName;

        static Stream stdout;
        static string baseDir;     // 本程式所在資料夾 (擴充功能資料夾本身，sing-box 在 core 子資料夾)
        static string exePath;
        static string runtimeDir;  // %LOCALAPPDATA%\DLsiteBoostHelper：設定、紀錄、Host manifest
        static string manifestPath;
        static string hostConfigPath;

        static Process coreProc;
        static bool coreStopping;
        static IntPtr jobHandle = IntPtr.Zero;
        static readonly LinkedList<string> coreTail = new LinkedList<string>();
        static StreamWriter coreLog;
        static Dictionary<string, object> lastStarted;

        // 本程式不內建任何節點：節點一律從使用者電腦上的 DLBooster 讀取。
        // DLBooster 的設定沒有附代理網域清單時，才使用這份 DLsite 網域清單。
        static readonly string[] DefaultRules = {
            "*.dlsite.com", "*.dlsite.jp", "*.dlaf.jp", "*.ci-en.net", "*.ci-en.jp", "*.chobit.cc",
            "*.eisys-bcs.jp", "*.eisys.co.jp", "*.vivion-bcs.com", "*.nijiyome.jp", "*.nijiyome.com",
            "*.comipo.app"
        };

        public const string MsgDlboosterMissing =
            "找不到 DLBooster：請先下載 DLBooster，並在擴充功能選項頁選擇 DLBooster 主程式資料夾";
        public const string MsgNoNodes =
            "DLBooster 資料夾內讀不到節點清單：請先開啟一次 DLBooster，或在擴充功能選項頁重新設定 DLBooster 主程式資料夾";

        [STAThread]
        static int Main(string[] args)
        {
            exePath = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName);
            baseDir = Path.GetDirectoryName(exePath);
            runtimeDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DLsiteBoostHelper");
            manifestPath = Path.Combine(runtimeDir, HostName + ".json");
            hostConfigPath = Path.Combine(runtimeDir, "host-config.json");
            try { Directory.CreateDirectory(runtimeDir); } catch { }

            bool fromChrome = args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);
            if (!fromChrome) return Installer.Run(args);
            return RunNativeMessaging(args);
        }

        static int RunNativeMessaging(string[] args)
        {
            Log("host start; args=" + string.Join(" ", args));

            Stream stdin = Console.OpenStandardInput();
            stdout = Console.OpenStandardOutput();
            try
            {
                while (true)
                {
                    Dictionary<string, object> msg = ReadMessage(stdin);
                    if (msg == null) break; // EOF：Chrome 端已斷線
                    try { Handle(msg); }
                    catch (Exception e)
                    {
                        Log("handle error: " + e);
                        Reply(msg, "error", new Dictionary<string, object> { { "message", e.Message } });
                    }
                }
            }
            catch (Exception e) { Log("main loop error: " + e); }
            finally
            {
                StopCore();
                Log("host exit");
            }
            return 0;
        }

        // ---------------------------------------------------------------- messaging

        static Dictionary<string, object> ReadMessage(Stream s)
        {
            byte[] lenBuf = ReadExactly(s, 4);
            if (lenBuf == null) return null;
            int len = BitConverter.ToInt32(lenBuf, 0);
            if (len <= 0 || len > 64 * 1024 * 1024) return null;
            byte[] body = ReadExactly(s, len);
            if (body == null) return null;
            string text = Encoding.UTF8.GetString(body);
            return Json.DeserializeObject(text) as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        static byte[] ReadExactly(Stream s, int n)
        {
            byte[] buf = new byte[n];
            int off = 0;
            while (off < n)
            {
                int r = s.Read(buf, off, n - off);
                if (r <= 0) return null;
                off += r;
            }
            return buf;
        }

        static void Send(Dictionary<string, object> obj)
        {
            byte[] body = Encoding.UTF8.GetBytes(Json.Serialize(obj));
            byte[] len = BitConverter.GetBytes(body.Length);
            lock (OutLock)
            {
                try
                {
                    stdout.Write(len, 0, 4);
                    stdout.Write(body, 0, body.Length);
                    stdout.Flush();
                }
                catch (Exception e) { Log("send failed: " + e.Message); }
            }
        }

        static void Reply(Dictionary<string, object> req, string type, Dictionary<string, object> data)
        {
            var o = data ?? new Dictionary<string, object>();
            o["type"] = type;
            object id;
            if (req != null && req.TryGetValue("id", out id)) o["id"] = id;
            Send(o);
        }

        static void Handle(Dictionary<string, object> msg)
        {
            object cmdObj;
            string cmd = msg.TryGetValue("cmd", out cmdObj) ? Convert.ToString(cmdObj) : "";
            switch (cmd)
            {
                case "ping":
                    Reply(msg, "pong", null);
                    break;
                case "start":
                    lock (CoreLock)
                    {
                        if (coreProc != null && !coreProc.HasExited && lastStarted != null)
                        {
                            Reply(msg, "started", new Dictionary<string, object>(lastStarted));
                            break;
                        }
                        Reply(msg, "started", StartCore());
                    }
                    break;
                case "restart":
                    lock (CoreLock)
                    {
                        StopCore();
                        Reply(msg, "started", StartCore());
                    }
                    break;
                case "stop":
                    lock (CoreLock) { StopCore(); }
                    Reply(msg, "stopped", null);
                    break;
                case "status":
                    Reply(msg, "status", Status());
                    break;
                case "setConfig":
                    {
                        object d;
                        string dir = msg.TryGetValue("dlboosterDir", out d) && d != null ? d.ToString().Trim().Trim('"') : "";
                        if (dir.Length > 0 && !IsDlboosterDir(dir))
                            throw new Exception("此資料夾內找不到 DLBooster 的 user\\settings.dat 或 config.yaml：" + dir);
                        WriteHostConfig(dir);
                        Reply(msg, "status", Status());
                    }
                    break;
                case "browseDir":
                    // 開啟 Windows 的資料夾選擇視窗 (擴充功能的網頁無法取得資料夾的完整路徑，所以由本程式開啟)
                    {
                        string initial = DlboosterDir() ?? ConfiguredDlboosterDir() ?? Path.GetDirectoryName(baseDir);
                        string picked = FolderPicker.Pick("選擇 DLBooster 主程式資料夾 (DLBooster.exe 所在的資料夾)", initial);
                        if (picked == null)
                        {
                            var st = Status();
                            st["cancelled"] = true;
                            Reply(msg, "status", st);
                            break;
                        }
                        string dir = NormalizeDlboosterDir(picked);
                        if (dir == null)
                            throw new Exception("這個資料夾不是 DLBooster 主程式資料夾 (找不到 DLBooster.exe 旁邊的 user\\settings.dat 或 config.yaml)：" + picked +
                                "\n請選擇 DLBooster.exe 所在的資料夾；如果還沒有 DLBooster，請先下載並開啟一次。");
                        WriteHostConfig(dir);
                        var r = Status();
                        r["picked"] = dir;
                        Reply(msg, "status", r);
                    }
                    break;
                case "uninstall":
                    lock (CoreLock) { StopCore(); }
                    Unregister();
                    Reply(msg, "uninstalled", null);
                    break;
                default:
                    Reply(msg, "error", new Dictionary<string, object> { { "message", "unknown cmd: " + cmd } });
                    break;
            }
        }

        // ---------------------------------------------------------------- settings

        public static bool IsDlboosterDir(string dir)
        {
            try
            {
                return Directory.Exists(dir) &&
                    (File.Exists(Path.Combine(dir, "user", "settings.dat")) || File.Exists(Path.Combine(dir, "config.yaml")));
            }
            catch { return false; }
        }

        // 使用者選的資料夾不一定剛好是主程式資料夾：也接受選到它的子資料夾 (user、bin…)
        // 或上一層 (裡面只有一個 DLBooster 資料夾時)
        static string NormalizeDlboosterDir(string picked)
        {
            if (IsDlboosterDir(picked)) return picked;
            string parent = Path.GetDirectoryName(picked);
            if (!string.IsNullOrEmpty(parent) && IsDlboosterDir(parent)) return parent;
            try
            {
                string found = null;
                foreach (string sub in Directory.GetDirectories(picked))
                {
                    if (!File.Exists(Path.Combine(sub, "DLBooster.exe")) || !IsDlboosterDir(sub)) continue;
                    if (found != null) return null; // 有多個：請使用者自己選
                    found = sub;
                }
                return found;
            }
            catch { return null; }
        }

        // 自動偵測 DLBooster 主程式資料夾：
        // 1. 從本程式往上找 (擴充功能放在 DLBooster 資料夾內)
        // 2. 擴充功能資料夾旁邊的資料夾 (例如 ...\DLBooster_1.3.4 與 ...\DLsite-Boost-Helper 放在同一層)；
        //    有多個時取 settings.dat 最新的
        public static string DetectDlboosterDir()
        {
            string d = baseDir;
            for (int i = 0; i < 4 && !string.IsNullOrEmpty(d); i++)
            {
                if (IsDlboosterDir(d)) return d;
                d = Path.GetDirectoryName(d);
            }

            string best = null;
            DateTime bestTime = DateTime.MinValue;
            try
            {
                string parent = Path.GetDirectoryName(baseDir);
                if (string.IsNullOrEmpty(parent)) return null;
                foreach (string sub in Directory.GetDirectories(parent))
                {
                    if (string.Equals(sub, baseDir, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(Path.Combine(sub, "DLBooster.exe")) || !IsDlboosterDir(sub)) continue;
                    string dat = Path.Combine(sub, "user", "settings.dat");
                    DateTime t = File.Exists(dat) ? File.GetLastWriteTimeUtc(dat) : DateTime.MinValue.AddTicks(1);
                    if (best == null || t > bestTime) { best = sub; bestTime = t; }
                }
            }
            catch (Exception e) { Log("detect: " + e.Message); }
            return best;
        }

        static string ConfiguredDlboosterDir()
        {
            try
            {
                if (File.Exists(hostConfigPath))
                {
                    var cfg = Json.DeserializeObject(File.ReadAllText(hostConfigPath, Encoding.UTF8)) as Dictionary<string, object>;
                    object d;
                    if (cfg != null && cfg.TryGetValue("dlboosterDir", out d) && d != null && d.ToString().Length > 0)
                        return d.ToString();
                }
            }
            catch (Exception e) { Log("host-config.json: " + e.Message); }
            return null;
        }

        static string DlboosterDir()
        {
            string c = ConfiguredDlboosterDir();
            if (c != null && IsDlboosterDir(c)) return c;
            return DetectDlboosterDir();
        }

        static void WriteHostConfig(string dir)
        {
            Directory.CreateDirectory(runtimeDir);
            File.WriteAllText(hostConfigPath, Json.Serialize(new Dictionary<string, object> { { "dlboosterDir", dir ?? "" } }), new UTF8Encoding(false));
        }

        static string CorePath()
        {
            string p = Path.Combine(baseDir, "core", "sing-box.exe");
            if (File.Exists(p)) return p;
            return Path.Combine(baseDir, "sing-box.exe");
        }

        static Dictionary<string, object> Status()
        {
            ProxySettings s = LoadSettings();
            string core = CorePath();
            return new Dictionary<string, object> {
                { "version", Version },
                { "exePath", exePath },
                { "registered", IsRegisteredHere() },
                { "runtimeDir", runtimeDir },
                { "dlboosterDir", DlboosterDir() ?? "" },
                { "configuredDir", ConfiguredDlboosterDir() ?? "" },
                { "dlboosterReady", s.Nodes.Count > 0 },
                { "dlboosterError", s.Error ?? "" },
                { "source", s.Source ?? "" },
                { "nodeCount", s.Nodes.Count },
                { "coreFound", File.Exists(core) }
            };
        }

        static Dictionary<string, object> DecodeJwtPayload(string token)
        {
            string[] parts = token.Trim().Split('.');
            if (parts.Length < 2) return null;
            string p = parts[1].Replace('-', '+').Replace('_', '/');
            while (p.Length % 4 != 0) p += "=";
            string text = Encoding.UTF8.GetString(Convert.FromBase64String(p));
            return Json.DeserializeObject(text) as Dictionary<string, object>;
        }

        static string BootstrapFromYaml(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            var sb = new StringBuilder();
            bool inBlock = false;
            foreach (string line in lines)
            {
                if (!inBlock)
                {
                    if (Regex.IsMatch(line, @"^\s*bootstrap:\s*>-?\s*$")) inBlock = true;
                    continue;
                }
                if (line.Length > 0 && !char.IsWhiteSpace(line[0])) break;
                if (line.Trim().Length == 0) break;
                sb.Append(line.Trim());
            }
            return sb.ToString();
        }

        static ProxySettings LoadSettings()
        {
            string dir = DlboosterDir();
            var candidates = new List<KeyValuePair<string, Func<string>>>();
            if (dir != null)
            {
                string dat = Path.Combine(dir, "user", "settings.dat");
                string yaml = Path.Combine(dir, "config.yaml");
                candidates.Add(new KeyValuePair<string, Func<string>>(dat, delegate { return File.ReadAllText(dat); }));
                candidates.Add(new KeyValuePair<string, Func<string>>(yaml, delegate { return BootstrapFromYaml(yaml); }));
            }

            foreach (var c in candidates)
            {
                try
                {
                    if (!File.Exists(c.Key)) continue;
                    var payload = DecodeJwtPayload(c.Value());
                    var s = FromPayload(payload);
                    if (s != null && s.Nodes.Count > 0)
                    {
                        s.Source = c.Key;
                        return s;
                    }
                }
                catch (Exception e) { Log("load " + c.Key + ": " + e.Message); }
            }

            // 沒有內建節點：找不到 DLBooster 時回傳空清單與錯誤訊息
            return new ProxySettings { Source = "", Error = dir == null ? MsgDlboosterMissing : MsgNoNodes };
        }

        static ProxySettings FromPayload(Dictionary<string, object> payload)
        {
            if (payload == null) return null;
            object up;
            if (!payload.TryGetValue("upstreams", out up)) return null;
            var ups = up as Dictionary<string, object>;
            if (ups == null) return null;
            var s = new ProxySettings();
            object routes, rules;
            if (ups.TryGetValue("routes", out routes) && routes is object[])
                foreach (object r in (object[])routes)
                {
                    var n = ParseRoute(Convert.ToString(r));
                    if (n != null) s.Nodes.Add(n);
                }
            if (ups.TryGetValue("rules", out rules) && rules is object[])
                foreach (object r in (object[])rules) s.Rules.Add(Convert.ToString(r));
            if (s.Rules.Count == 0) s.Rules.AddRange(DefaultRules);
            return s;
        }

        // vm://<uuid>@<host>:<port>?<query>#<name>
        static NodeInfo ParseRoute(string url)
        {
            var m = Regex.Match(url ?? "", @"^vm(?:ess)?://([^@]+)@(\[[^\]]+\]|[^:/?#]+):(\d+)/?(?:\?([^#]*))?(?:#(.*))?$");
            if (!m.Success) { Log("skip unsupported route: " + url); return null; }
            var n = new NodeInfo
            {
                Uuid = Uri.UnescapeDataString(m.Groups[1].Value),
                Server = m.Groups[2].Value.Trim('[', ']'),
                Port = int.Parse(m.Groups[3].Value),
                Name = m.Groups[5].Success && m.Groups[5].Value.Length > 0
                    ? Uri.UnescapeDataString(m.Groups[5].Value)
                    : m.Groups[2].Value
            };
            if (m.Groups[4].Success)
            {
                foreach (string kv in m.Groups[4].Value.Split('&'))
                {
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = kv.Substring(0, eq), v = Uri.UnescapeDataString(kv.Substring(eq + 1));
                    if (k == "security" || k == "scy") n.Security = v;
                    else if (k == "aid" || k == "alterId") { int a; if (int.TryParse(v, out a)) n.AlterId = a; }
                }
            }
            return n;
        }

        // ---------------------------------------------------------------- core

        static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        static string RandomHex(int bytes)
        {
            var b = new byte[bytes];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            var sb = new StringBuilder();
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        static Dictionary<string, object> StartCore()
        {
            string corePath = CorePath();
            if (!File.Exists(corePath))
                throw new Exception("找不到 sing-box.exe：" + corePath);

            ProxySettings settings = LoadSettings();
            if (settings.Nodes.Count == 0) throw new Exception(settings.Error ?? MsgDlboosterMissing);
            int proxyPort = FreePort();
            int apiPort = FreePort();
            while (apiPort == proxyPort) apiPort = FreePort();
            string secret = RandomHex(16);

            // 節點名稱需唯一
            var tags = new List<string>();
            var outbounds = new List<object>();
            var nodesOut = new List<object>();
            foreach (var n in settings.Nodes)
            {
                string tag = n.Name;
                int i = 2;
                while (tags.Contains(tag)) tag = n.Name + " (" + (i++) + ")";
                tags.Add(tag);
                outbounds.Add(new Dictionary<string, object> {
                    { "type", "vmess" }, { "tag", tag }, { "server", n.Server }, { "server_port", n.Port },
                    { "uuid", n.Uuid }, { "security", n.Security }, { "alter_id", n.AlterId }
                });
                nodesOut.Add(new Dictionary<string, object> { { "name", tag }, { "server", n.Server }, { "port", n.Port } });
            }
            outbounds.Insert(0, new Dictionary<string, object> {
                { "type", "selector" }, { "tag", "proxy" }, { "outbounds", tags.ToArray() },
                { "default", tags[0] }, { "interrupt_exist_connections", true }
            });

            string origin = Environment.GetCommandLineArgs().Length > 1 ? Environment.GetCommandLineArgs()[1].TrimEnd('/') : "";
            var config = new Dictionary<string, object> {
                { "log", new Dictionary<string, object> { { "level", "warn" }, { "timestamp", true } } },
                { "dns", new Dictionary<string, object> { { "servers", new object[] {
                    new Dictionary<string, object> { { "type", "local" }, { "tag", "local" } } } } } },
                { "inbounds", new object[] { new Dictionary<string, object> {
                    { "type", "mixed" }, { "tag", "in" }, { "listen", "127.0.0.1" }, { "listen_port", proxyPort } } } },
                { "outbounds", outbounds.ToArray() },
                { "route", new Dictionary<string, object> { { "final", "proxy" }, { "default_domain_resolver", "local" } } },
                { "experimental", new Dictionary<string, object> { { "clash_api", new Dictionary<string, object> {
                    { "external_controller", "127.0.0.1:" + apiPort }, { "secret", secret },
                    { "access_control_allow_origin", origin.StartsWith("chrome-extension://") ? new object[] { origin } : new object[0] }
                } } } }
            };
            string cfgPath = Path.Combine(runtimeDir, "sing-box.json");
            File.WriteAllText(cfgPath, Json.Serialize(config), new UTF8Encoding(false));

            OpenCoreLog();
            var psi = new ProcessStartInfo
            {
                FileName = corePath,
                Arguments = "run --disable-color -c \"" + cfgPath + "\"",
                WorkingDirectory = runtimeDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                // 三個標準串流都要重新導向，否則子程序會繼承 Chrome 的通訊管線
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { CoreLine(e.Data); };
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { CoreLine(e.Data); };
            coreStopping = false;
            p.Exited += delegate { OnCoreExited(p); };
            p.Start();
            AssignToJob(p);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            coreProc = p;
            Log("core started pid=" + p.Id + " proxy=" + proxyPort + " api=" + apiPort + " nodes=" + tags.Count + " source=" + settings.Source);

            // 等待連接埠就緒
            var sw = Stopwatch.StartNew();
            while (true)
            {
                if (p.HasExited)
                    throw new Exception("sing-box 啟動失敗 (exit " + p.ExitCode + ")：" + string.Join(" | ", TailLines()));
                if (PortOpen(proxyPort) && PortOpen(apiPort)) break;
                if (sw.ElapsedMilliseconds > 15000)
                {
                    StopCore();
                    throw new Exception("sing-box 啟動逾時");
                }
                Thread.Sleep(100);
            }

            lastStarted = new Dictionary<string, object> {
                { "proxyPort", proxyPort }, { "apiPort", apiPort }, { "secret", secret },
                { "nodes", nodesOut.ToArray() }, { "rules", settings.Rules.ToArray() },
                { "source", settings.Source }, { "pid", p.Id }
            };
            return new Dictionary<string, object>(lastStarted);
        }

        static bool PortOpen(int port)
        {
            try
            {
                using (var c = new TcpClient())
                {
                    var ar = c.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(300)) return false;
                    c.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        static void StopCore()
        {
            Process p = coreProc;
            coreProc = null;
            lastStarted = null;
            if (p == null) return;
            coreStopping = true;
            try
            {
                if (!p.HasExited)
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
            }
            catch (Exception e) { Log("stop core: " + e.Message); }
            Log("core stopped");
        }

        static void OnCoreExited(Process p)
        {
            int code = -1;
            try { code = p.ExitCode; } catch { }
            Log("core exited code=" + code + (coreStopping ? " (requested)" : " (unexpected)"));
            if (coreStopping || p != coreProc) return;
            Send(new Dictionary<string, object> {
                { "type", "core-exited" }, { "code", code }, { "tail", TailLines() }
            });
        }

        static void OpenCoreLog()
        {
            lock (coreTail)
            {
                coreTail.Clear();
                try
                {
                    if (coreLog != null) coreLog.Dispose();
                    coreLog = new StreamWriter(Path.Combine(runtimeDir, "core.log"), false, new UTF8Encoding(false));
                    coreLog.AutoFlush = true;
                }
                catch { coreLog = null; }
            }
        }

        static void CoreLine(string line)
        {
            if (line == null) return;
            lock (coreTail)
            {
                coreTail.AddLast(line);
                while (coreTail.Count > 30) coreTail.RemoveFirst();
                try { if (coreLog != null) coreLog.WriteLine(line); } catch { }
            }
        }

        static string[] TailLines()
        {
            lock (coreTail)
            {
                var arr = new string[coreTail.Count];
                coreTail.CopyTo(arr, 0);
                return arr;
            }
        }

        // ---------------------------------------------------------------- job object

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateJobObject(IntPtr attrs, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint len);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        static void AssignToJob(Process p)
        {
            try
            {
                if (jobHandle == IntPtr.Zero)
                {
                    jobHandle = CreateJobObject(IntPtr.Zero, null);
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    if (!SetInformationJobObject(jobHandle, 9, ref info, (uint)Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION))))
                        Log("SetInformationJobObject failed: " + Marshal.GetLastWin32Error());
                }
                if (!AssignProcessToJobObject(jobHandle, p.Handle))
                    Log("AssignProcessToJobObject failed: " + Marshal.GetLastWin32Error());
            }
            catch (Exception e) { Log("job object: " + e.Message); }
        }

        // ---------------------------------------------------------------- registration

        public static string RegisteredManifest()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RegPath))
                return k == null ? null : k.GetValue("") as string;
        }

        // 目前註冊的 host 執行檔 (可能是其他資料夾的舊副本)
        public static string RegisteredExe()
        {
            try
            {
                string m = RegisteredManifest();
                if (m == null || !File.Exists(m)) return null;
                var obj = Json.DeserializeObject(File.ReadAllText(m, Encoding.UTF8)) as Dictionary<string, object>;
                object p;
                return obj != null && obj.TryGetValue("path", out p) && p != null ? p.ToString() : null;
            }
            catch { return null; }
        }

        public static bool IsRegisteredHere()
        {
            string e = RegisteredExe();
            return e != null && string.Equals(Path.GetFullPath(e), exePath, StringComparison.OrdinalIgnoreCase);
        }

        public static void Register()
        {
            Directory.CreateDirectory(runtimeDir);
            var manifest = new Dictionary<string, object> {
                { "name", HostName },
                { "description", "DLsite-Boost-Helper native host (sing-box launcher)" },
                { "path", exePath },
                { "type", "stdio" },
                { "allowed_origins", new object[] { "chrome-extension://" + ExtensionId + "/" } }
            };
            File.WriteAllText(manifestPath, Json.Serialize(manifest), new UTF8Encoding(false));
            using (var k = Registry.CurrentUser.CreateSubKey(RegPath)) k.SetValue("", manifestPath);
            string c = ConfiguredDlboosterDir();
            if (c == null || !IsDlboosterDir(c)) WriteHostConfig(DetectDlboosterDir());
            Log("registered " + exePath);
        }

        public static void Unregister()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(RegPath, false); } catch (Exception e) { Log("unregister: " + e.Message); }
            foreach (string f in new[] { manifestPath, hostConfigPath, Path.Combine(runtimeDir, "sing-box.json") })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
            Log("unregistered " + exePath);
        }

        public static string FindDlboosterDir() { return DlboosterDir(); }
        public static string GetExePath() { return exePath; }
        public static string GetRuntimeDir() { return runtimeDir; }

        // ---------------------------------------------------------------- log

        static void Log(string text)
        {
            try
            {
                string path = Path.Combine(runtimeDir, "host.log");
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + text + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // 直接執行 (雙擊) 時的安裝 / 解除安裝介面
    static class Installer
    {
        const string Title = "DLsite-Boost-Helper";

        public static int Run(string[] args)
        {
            bool quiet = false, install = false, uninstall = false;
            foreach (string a in args)
            {
                string x = a.ToLowerInvariant().TrimStart('/', '-');
                if (x == "quiet" || x == "q") quiet = true;
                else if (x == "install") install = true;
                else if (x == "uninstall") uninstall = true;
            }
            try
            {
                if (install)
                {
                    Host.Register();
                    if (!quiet) Info(InstalledText());
                    return 0;
                }
                if (uninstall)
                {
                    KillOtherHosts();
                    Host.Unregister();
                    if (!quiet) Info("已解除安裝本機程式。");
                    return 0;
                }

                Application.EnableVisualStyles();
                DialogResult r;
                using (var dlg = MainDialog()) r = dlg.ShowDialog();
                if (r == DialogResult.Yes)
                {
                    Host.Register();
                    Info(InstalledText());
                }
                else if (r == DialogResult.No)
                {
                    DialogResult c;
                    using (var confirm = ConfirmUninstallDialog()) c = confirm.ShowDialog();
                    if (c == DialogResult.Yes)
                    {
                        KillOtherHosts();
                        Host.Unregister();
                        Info("已解除安裝本機程式。\n\n若也要移除擴充功能，請到 chrome://extensions 移除。");
                    }
                }
                return 0;
            }
            catch (Exception e)
            {
                if (!quiet) MessageBox.Show("發生錯誤：" + e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        // 主畫面：[取消] ............ [解除安裝] [安裝]
        public static ChoiceDialog MainDialog()
        {
            string current = Host.RegisteredExe();
            bool here = Host.IsRegisteredHere();
            string state, primary;
            if (current == null) { state = "尚未安裝"; primary = "安裝"; }
            else if (here) { state = "已安裝"; primary = "修復安裝"; }
            else { state = "已安裝在其他位置：\n" + current; primary = "安裝到此位置"; }

            return new ChoiceDialog(
                "DLsite-Boost-Helper 本機程式 v" + Host.Version,
                "目前狀態：" + state + "\n\n安裝只會註冊到目前使用者的 Chrome，不需要系統管理員權限，也不會開機常駐。\n" +
                "本擴充功能需要搭配 DLBooster 使用 (無內建節點)。",
                "本程式位置：", Host.GetExePath(),
                SystemIcons.Information,
                "取消", "解除安裝", current != null, primary);
        }

        // 確認解除安裝：[取消] ............ [解除安裝]
        public static ChoiceDialog ConfirmUninstallDialog()
        {
            return new ChoiceDialog(
                "確定要解除安裝本機程式嗎？",
                "正在使用的 DLsite 代理連線會中斷。\n資料夾內的檔案不會被刪除，之後可以再執行本程式重新安裝。",
                null, null,
                SystemIcons.Warning,
                "取消", null, false, "解除安裝");
        }

        static string InstalledText()
        {
            if (Host.FindDlboosterDir() == null)
                return "本機程式安裝完成。\n\n" +
                       "但還找不到 DLBooster：本擴充功能必須搭配 DLBooster 使用 (無內建節點)。\n" +
                       "請先到 https://dlbooster.com/global/ 下載 DLBooster，" +
                       "再到 Chrome 的擴充功能選項頁設定「DLBooster 主程式資料夾」。";
            return "本機程式安裝完成。\n\n已找到 DLBooster：" + Host.FindDlboosterDir() +
                   "\n\n回到 Chrome，在擴充功能選項頁按「重新檢查」，或直接開啟 DLsite、Ci-en 即可使用。";
        }

        static void Info(string text)
        {
            MessageBox.Show(text, Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // 結束正在執行的 host (其 sing-box 會因 Job Object 一併結束)
        static void KillOtherHosts()
        {
            int self = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName("DLsiteBoostHelperHost"))
            {
                try { if (p.Id != self) { p.Kill(); p.WaitForExit(2000); } } catch { }
            }
        }
    }

    // Windows Vista 以後的「選擇資料夾」視窗 (IFileOpenDialog + FOS_PICKFOLDERS)。
    // 本程式由 Chrome 在背景啟動，視窗可能被 Chrome 蓋住：用一個置頂的隱形視窗當擁有者，讓選擇視窗顯示在最上層。
    static class FolderPicker
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FileOpenDialogCoClass { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem ppv);

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

        const uint FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40, FOS_PATHMUSTEXIST = 0x800;
        const uint SIGDN_FILESYSPATH = 0x80058000;
        const int ERROR_CANCELLED_HR = unchecked((int)0x800704C7);

        // 回傳選擇的資料夾；按取消時回傳 null
        public static string Pick(string title, string initialDir)
        {
            using (var owner = new Form
            {
                ShowInTaskbar = false, TopMost = true, FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterScreen, Size = new Size(1, 1), Opacity = 0
            })
            {
                owner.Show();
                owner.Activate();
                SetForegroundWindow(owner.Handle);
                try
                {
                    var dlg = (IFileDialog)new FileOpenDialogCoClass();
                    uint opts;
                    dlg.GetOptions(out opts);
                    dlg.SetOptions(opts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
                    dlg.SetTitle(title);
                    dlg.SetOkButtonLabel("選擇此資料夾");
                    if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir))
                    {
                        try
                        {
                            IShellItem folder;
                            SHCreateItemFromParsingName(initialDir, IntPtr.Zero, typeof(IShellItem).GUID, out folder);
                            dlg.SetFolder(folder);
                        }
                        catch { }
                    }
                    int hr = dlg.Show(owner.Handle);
                    if (hr == ERROR_CANCELLED_HR) return null;
                    if (hr != 0) Marshal.ThrowExceptionForHR(hr);
                    IShellItem item;
                    dlg.GetResult(out item);
                    string path;
                    item.GetDisplayName(SIGDN_FILESYSPATH, out path);
                    return path;
                }
                catch (COMException)
                {
                    // 舊式資料夾選擇視窗 (備用)
                    using (var fb = new FolderBrowserDialog { Description = title, ShowNewFolderButton = false })
                    {
                        if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir)) fb.SelectedPath = initialDir;
                        return fb.ShowDialog(owner) == DialogResult.OK ? fb.SelectedPath : null;
                    }
                }
            }
        }
    }

    // 依功能標示按鈕的對話框 (取代只能顯示「是 / 否 / 取消」的 MessageBox)
    //   左下角：取消 (DialogResult.Cancel)
    //   右下角：次要動作 (DialogResult.No)、主要動作 (DialogResult.Yes，預設按鈕)
    class ChoiceDialog : Form
    {
        const int DialogWidth = 500;
        const int Pad = 20;
        const int IconSize = 32;
        const int ButtonHeight = 28;
        const int FooterHeight = 50;

        public ChoiceDialog(string heading, string body, string pathLabel, string path, Icon icon,
                            string cancelText, string secondaryText, bool secondaryEnabled, string primaryText)
        {
            Text = "DLsite-Boost-Helper";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Host.GetExePath()); } catch { }

            var top = new Panel { BackColor = SystemColors.Window, Location = Point.Empty };
            Controls.Add(top);

            top.Controls.Add(new PictureBox
            {
                Image = new Icon(icon, IconSize, IconSize).ToBitmap(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(IconSize, IconSize),
                Location = new Point(Pad, Pad)
            });

            int x = Pad + IconSize + 14;
            int w = DialogWidth - x - Pad;
            int y = Pad + 4;

            var headingFont = new Font(Font.FontFamily, Font.Size * 1.2f, FontStyle.Regular);
            y = AddLabel(top, heading, headingFont, Color.FromArgb(0, 51, 153), x, y, w) + 10;
            y = AddLabel(top, body, Font, SystemColors.WindowText, x, y, w);

            if (pathLabel != null)
            {
                y = AddLabel(top, pathLabel, Font, SystemColors.GrayText, x, y + 12, w);
                // 路徑用唯讀文字方塊：長路徑可在任意位置換行，也可以複製
                var flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
                int h = TextRenderer.MeasureText(path, Font, new Size(w, int.MaxValue), flags).Height + 2;
                var box = new TextBox
                {
                    Text = path, ReadOnly = true, Multiline = true, WordWrap = true,
                    BorderStyle = BorderStyle.None, BackColor = SystemColors.Window, TabStop = false,
                    Location = new Point(x, y + 2), Size = new Size(w, h)
                };
                top.Controls.Add(box);
                y += h + 2;
            }

            int topHeight = Math.Max(y, Pad + IconSize) + Pad;
            top.Size = new Size(DialogWidth, topHeight);

            var footer = new Panel { BackColor = SystemColors.Control, Location = new Point(0, topHeight), Size = new Size(DialogWidth, FooterHeight) };
            Controls.Add(footer);
            int by = (FooterHeight - ButtonHeight) / 2;

            var cancel = MakeButton(cancelText, DialogResult.Cancel);
            cancel.Location = new Point(Pad, by);
            footer.Controls.Add(cancel);

            var primary = MakeButton(primaryText, DialogResult.Yes);
            primary.Location = new Point(DialogWidth - Pad - primary.Width, by);
            footer.Controls.Add(primary);

            if (secondaryText != null)
            {
                var secondary = MakeButton(secondaryText, DialogResult.No);
                secondary.Location = new Point(primary.Left - 8 - secondary.Width, by);
                secondary.Enabled = secondaryEnabled;
                footer.Controls.Add(secondary);
            }

            AcceptButton = primary;
            CancelButton = cancel;
            ActiveControl = primary;
            ClientSize = new Size(DialogWidth, topHeight + FooterHeight);
        }

        static int AddLabel(Control parent, string text, Font font, Color color, int x, int y, int w)
        {
            var size = TextRenderer.MeasureText(text, font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak);
            parent.Controls.Add(new Label
            {
                Text = text, Font = font, ForeColor = color, AutoSize = false,
                Location = new Point(x, y), Size = new Size(w, size.Height + 2)
            });
            return y + size.Height + 2;
        }

        Button MakeButton(string text, DialogResult result)
        {
            int width = Math.Max(96, TextRenderer.MeasureText(text, Font).Width + 28);
            return new Button
            {
                Text = text, DialogResult = result, FlatStyle = FlatStyle.System,
                Size = new Size(width, ButtonHeight), UseVisualStyleBackColor = true
            };
        }
    }
}
