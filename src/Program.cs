using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace XpPrintProxy
{
    internal static class Engine
    {
        internal static string Arguments(string printer, string input)
        {
            // Only trusted local settings and a proxy-generated path go on the command line.
            if (input.Contains("\"") || input.EndsWith("\\") || printer.Contains("\"")
                || printer.Contains("%") || printer.EndsWith("\\")) throw new ArgumentException("Invalid argument");
            return "-q -dSAFER -dBATCH -dNOPAUSE -dNoCancel -sDEVICE=mswinpr2 " +
                "\"-sOutputFile=%printer%" + printer + "\" -f \"" + input + "\"";
        }

        internal static void Execute(string executable, string arguments, int timeoutMs)
        {
            var info = new ProcessStartInfo(executable, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = Path.GetDirectoryName(executable);
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.EnvironmentVariables.Remove("GS_OPTIONS");
            info.EnvironmentVariables.Remove("GS_LIB");
            info.EnvironmentVariables.Remove("GS_DEVICE");
            using (var process = Process.Start(info))
            {
                process.StandardInput.Close();
                // PostScript can print arbitrary data to stdout. Discard both streams
                // without buffering them in RAM or including document contents in logs.
                var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                if (!process.WaitForExit(timeoutMs))
                {
                    try { process.Kill(); }
                    catch (InvalidOperationException) { }
                    process.WaitForExit(5000);
                    throw new TimeoutException("Ghostscript がタイムアウトしました。再送前に Windows の印刷キューを確認してください。");
                }
                Task.WaitAll(new Task[] { stdout, stderr }, 3000);
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("Ghostscript exit code " + process.ExitCode);
            }
        }

        internal static void Print(Settings s, string file)
        {
            s.CheckPrinter();
            Execute(s.Ghostscript, Arguments(s.Printer, file), s.PrintSeconds * 1000);
        }

        internal static void Check(Settings s)
        {
            s.CheckPrinter();
            Execute(s.Ghostscript, "-q -dSAFER -dBATCH -dNOPAUSE -sDEVICE=nullpage -c \"showpage\"",
                s.PrintSeconds * 1000);
        }
    }

    internal static class Program
    {
        static readonly object Gate = new object();
        static readonly string LogFile = Path.Combine(Settings.Home, "proxy.log");
        static readonly string Spool = Path.Combine(Settings.Home, "spool");

        static void Log(string message)
        {
            lock (Gate)
            {
                string line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + " " + message;
                Console.WriteLine(line);
                try
                {
                    if (File.Exists(LogFile) && new FileInfo(LogFile).Length >= 2 * 1024 * 1024)
                    {
                        File.Delete(LogFile + ".1");
                        File.Move(LogFile, LogFile + ".1");
                    }
                    File.AppendAllText(LogFile, line + Environment.NewLine, Encoding.UTF8);
                }
                catch (Exception ex) { Console.Error.WriteLine("Log error: " + ex.Message); }
            }
        }

        static void Serve(Settings s, bool preview)
        {
            // The file lock is per Windows profile, including across concurrent logon sessions.
            using (var lease = new FileStream(Path.Combine(Settings.Home,"listener.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                Directory.CreateDirectory(Spool);
                foreach (var file in Directory.GetFiles(Spool, "*.ps"))
                    Log("STALE 前回の未処理ファイルです。自動再送しません。 " + file);
                if (!preview) Engine.Check(s);
                var server = new Receiver(s, Spool, delegate(string path)
                {
                    if (preview) Log("DRY-RUN 印刷せず破棄 " + Path.GetFileName(path));
                    else Engine.Print(s, path);
                }, Log);
                server.Start();
                ConsoleCancelEventHandler onCancel = delegate(object sender, ConsoleCancelEventArgs e)
                {
                    e.Cancel = true;
                    server.Stop();
                };
                Console.CancelKeyPress += onCancel;
                try
                {
                    Log((preview ? "DRY-RUN " : "PRINT ") + s.ListenAddress + ":" + s.Port +
                        " <- " + s.GuestAddress + " / " + s.Printer + "  [Ctrl+C で終了]");
                    server.Run();
                }
                finally { Console.CancelKeyPress -= onCancel; }
                Log("STOP");
            }
        }

        static int Main(string[] args)
        {
            try
            {
                string mode = args.Length == 1 ? args[0] : "";
                if (mode != "--setup" && mode != "--check" && mode != "--dry-run" &&
                    mode != "--run" && mode != "--test-print")
                {
                    Console.WriteLine("XpPrintProxy.exe --setup | --check | --dry-run | --test-print | --run");
                    return args.Length == 0 ? 0 : 2;
                }
                Directory.CreateDirectory(Settings.Home);
                if (mode == "--setup") { Settings.Setup(); return 0; }
                if (!File.Exists(Settings.Config)) throw new InvalidOperationException("先に --setup を実行してください。");
                Settings s = Settings.Load(Settings.Config);
                if (s == null) throw new InvalidDataException("設定が空です。");
                s.Validate();
                if (mode != "--test-print") s.CheckInterface();
                if (mode == "--check")
                {
                    Engine.Check(s);
                    Console.WriteLine("OK  Ghostscript (nullpage) / " + s.Printer);
                }
                else if (mode == "--test-print")
                {
                    string page = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-page.ps");
                    if (!File.Exists(page)) throw new FileNotFoundException(page);
                    Console.Write("A4 テストページを印刷しますか？ " + s.Printer + " [y/N] ");
                    if (String.Equals(Console.ReadLine(), "y", StringComparison.OrdinalIgnoreCase))
                    {
                        Engine.Print(s, page);
                        Log("OK テストページの Ghostscript 処理が終了しました。");
                    }
                }
                else Serve(s, mode == "--dry-run");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("ERROR  " + e.Message);
                return 1;
            }
        }
    }
}
