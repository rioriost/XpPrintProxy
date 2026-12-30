using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace XpPrintProxy
{
    internal static class Tests
    {
        static int count;
        static string root;
        static readonly string Self = System.Reflection.Assembly.GetExecutingAssembly().Location;
        const string Printer = "Canon 日本語 Test (USB)";
        const string PS = "%!PS-Adobe-3.0\r\nshowpage\r\n%%EOF\r\n";

        static void Assert(bool ok, string name)
        {
            if (!ok) throw new Exception("FAIL " + name);
            Console.WriteLine("PASS " + name);
            count++;
        }

        static void Reject<T>(Action action, string name) where T : Exception
        {
            try { action(); }
            catch (T) { Assert(true, name); return; }
            throw new Exception("Missing rejection: " + name);
        }

        static void TestConfig()
        {
            var s = new Settings { ListenAddress = "192.168.45.1", GuestAddress = "192.168.45.7",
                Ghostscript = @"C:\Program Files\gs\bin\gswin64c.exe", Printer = Printer };
            string file = Path.Combine(root, "settings.json");
            s.Save(file);
            s = Settings.Load(file);
            s.Validate();
            Assert(s.Printer == Printer && s.Port == 9100 && s.QueueDepth == 4, "JSON Unicode round trip");
            s.ListenAddress = "0.0.0.0";
            Reject<InvalidDataException>(s.Validate, "wildcard");
            s.ListenAddress = s.GuestAddress;
            Reject<InvalidDataException>(s.Validate, "same address");
            s.ListenAddress = "192.168.45.1";
            s.GuestAddress = "8.8.8.8";
            Reject<InvalidDataException>(s.Validate, "public peer");
            s.GuestAddress = "192.168.45.7";
            s.PrintSeconds = 0;
            Reject<InvalidDataException>(s.Validate, "invalid timeout");
            s.PrintSeconds = 60;
            s.Printer = "bad\"name";
            Reject<InvalidDataException>(s.Validate, "quote injection");
        }

        static int Mock(string[] args)
        {
            if (args[0] == "hang") { Thread.Sleep(15000); return 0; }
            if (args[0] == "fail") return 23;
            string[] expected = { "-q", "-dSAFER", "-dBATCH", "-dNOPAUSE", "-dNoCancel",
                "-sDEVICE=mswinpr2", "-sOutputFile=%printer%" + Printer, "-f" };
            if (args.Length != 9 || !args.Take(8).SequenceEqual(expected) ||
                !File.ReadAllBytes(args[8]).SequenceEqual(Encoding.ASCII.GetBytes(PS))) return 24;
            Console.Write(new string('a', 128*1024));
            Console.Error.Write(new string('b', 128*1024));
            return 0;
        }

        static void TestProcess()
        {
            string path = Path.Combine(root, "日本語 path.ps");
            File.WriteAllText(path, PS, Encoding.ASCII);
            Engine.Execute(Self, Engine.Arguments(Printer, path), 15000);
            Assert(true, "mock process: argv, Unicode, stdout and stderr");
            Reject<InvalidOperationException>(() => Engine.Execute(Self, "fail", 10000), "nonzero child exit");
            Reject<TimeoutException>(() => Engine.Execute(Self, "hang", 1000), "child timeout");
        }

        static void Send(int port, byte[] bytes)
        {
            using (var client = new TcpClient())
            {
                client.Connect(IPAddress.Loopback, port);
                var stream = client.GetStream();
                int split = Math.Min(1, bytes.Length);
                if (split > 0) stream.Write(bytes, 0, split);
                if (bytes.Length > split) stream.Write(bytes, split, bytes.Length - split);
                client.Client.Shutdown(SocketShutdown.Send);
            }
        }

        static string Next(BlockingCollection<string> events, string prefix)
        {
            string text;
            if (!events.TryTake(out text, 15000) || !text.StartsWith(prefix, StringComparison.Ordinal))
                throw new Exception("Expected " + prefix + ", got " + text);
            return text;
        }

        static void TestTcp(bool deny)
        {
            var config = new Settings { ListenAddress = "127.0.0.1", GuestAddress = deny ? "127.0.0.2" : "127.0.0.1",
                Port = 0, MaxJobMiB = 1, IdleSeconds = 1, QueueDepth = 2 };
            string spool = Path.Combine(root, "test spool");
            var events = new BlockingCollection<string>();
            var jobs = new List<byte[]>();
            var receiver = new Receiver(config, spool, delegate(string file)
            {
                jobs.Add(File.ReadAllBytes(file));
                if (jobs.Count == 1) Engine.Execute(Self, Engine.Arguments(Printer, file), 15000);
                if (jobs.Count == 3) throw new Exception("simulated error");
            }, delegate(string msg) { if (!msg.StartsWith("RECEIVED ")) events.Add(msg); });
            int port = receiver.Start();
            var thread = new Thread(receiver.Run);
            thread.IsBackground = true;
            thread.Start();
            try
            {
                if (deny)
                {
                    using (var probe = new TcpClient("127.0.0.1", port))
                        Next(events, "DENIED");
                    Assert(jobs.Count == 0, "deny wrong peer");
                    return;
                }
                var plain = Encoding.ASCII.GetBytes(PS);
                Send(port, new byte[0]);
                Send(port, Encoding.ASCII.GetBytes("not postscript"));
                Next(events, "REJECTED");
                Assert(jobs.Count == 0, "empty probe and malformed input");
                Send(port, Encoding.ASCII.GetBytes("\x04\x1b%-12345X@PJL ENTER LANGUAGE=POSTSCRIPT\r\n" +
                    PS + "\x04\x1b%-12345X@PJL EOJ\r\n\x1b%-12345X"));
                Next(events, "OK");
                Assert(jobs.Single().SequenceEqual(plain), "TCP -> PJL stripping -> mock engine");
                var binary = plain.Concat(Enumerable.Range(0, 100000).Select(i => (byte)(i % 256))).Concat(plain).ToArray();
                Send(port, new byte[]{4}.Concat(binary).ToArray());
                Next(events, "OK");
                Assert(jobs[1].SequenceEqual(binary), "binary preservation across buffers");
                using (var incomplete = new TcpClient("127.0.0.1", port))
                {
                    incomplete.GetStream().Write(plain, 0, plain.Length);
                    Next(events, "REJECTED");
                }
                Assert(jobs.Count == 2, "idle timeout never submits partial input");
                try { Send(port, plain.Concat(new byte[1048576]).ToArray()); }
                catch (IOException) { }
                catch (SocketException) { }
                Next(events, "REJECTED");
                Assert(jobs.Count == 2, "oversize input");
                Send(port, plain);
                Send(port, plain);
                Next(events, "FAILED");
                Next(events, "OK");
                Assert(jobs.Count == 4, "worker continues after one failure without retry");
            }
            finally
            {
                receiver.Stop();
                Assert(thread.Join(5000), "listener shutdown");
                Assert(Directory.GetFiles(spool).Length == 0, "spool cleanup");
                events.Dispose();
            }
        }

        public static int Main(string[] args)
        {
            if (args.Length > 0) return Mock(args);
            root = Path.Combine(Path.GetTempPath(), "XpPrintProxy " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                TestConfig();
                TestProcess();
                TestTcp(false);
                TestTcp(true);
                Console.WriteLine("All tests passed: " + count);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally { Directory.Delete(root, true); }
        }
    }
}
