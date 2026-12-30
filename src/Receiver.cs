using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace XpPrintProxy
{
    internal static class PostScript
    {
        const string Uel = "\x1b%-12345X";

        // Normalize only the printer transport wrapper. Keep binary font/image data intact.
        static int Header(byte[] buffer, int count)
        {
            string text = Encoding.ASCII.GetString(buffer, 0, count);
            int i = 0;
            while (i < count)
            {
                char c = text[i];
                if (c == (char)4 || c == ' ' || c == '\t' || c == '\r' || c == '\n') { i++; continue; }
                if (text.IndexOf(Uel, i, StringComparison.Ordinal) == i) { i += Uel.Length; continue; }
                if (text.IndexOf("@PJL", i, StringComparison.OrdinalIgnoreCase) == i)
                {
                    int next = text.IndexOf('\n', i);
                    if (next < 0) break;
                    i = next + 1;
                    continue;
                }
                if (text.IndexOf("%!", i, StringComparison.Ordinal) == i) return i;
                break;
            }
            throw new InvalidDataException("PostScript のヘッダーがありません。XP の PS ドライバーを確認してください。");
        }

        internal static long Receive(TcpClient client, string output, long maxBytes, int idleMs, int totalMs)
        {
            var timer = Stopwatch.StartNew();
            var buffer = new byte[65536];
            long bytes = 0;
            var source = client.GetStream();
            using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                for (;;)
                {
                    long remaining = totalMs - timer.ElapsedMilliseconds;
                    if (remaining <= 0) throw new TimeoutException("受信の制限時間を超過しました。");
                    source.ReadTimeout = (int)Math.Min(idleMs, remaining);
                    int n = source.Read(buffer, 0, buffer.Length);
                    if (n == 0) break; // A clean TCP FIN, never a timeout, ends a RAW job.
                    bytes += n;
                    if (bytes > maxBytes) throw new InvalidDataException("ジョブサイズの上限を超過しました。");
                    file.Write(buffer, 0, n);
                }
                if (bytes == 0) return 0; // Port availability probe
                file.Position = 0;
                int start = Header(buffer, file.Read(buffer, 0, 8192));
                long tail = Math.Max(start, bytes - 8192);
                file.Position = tail;
                int size = file.Read(buffer, 0, 8192);
                string suffix = Encoding.ASCII.GetString(buffer, 0, size);
                int marker = suffix.LastIndexOf(Uel, StringComparison.Ordinal);
                while (marker >= 0)
                {
                    string wrapper = suffix.Substring(marker + Uel.Length).Trim(' ', '\t', '\r', '\n', (char)4);
                    if (wrapper.Length > 0 && !wrapper.StartsWith("@PJL", StringComparison.OrdinalIgnoreCase)) break;
                    suffix = suffix.Substring(0, marker);
                    marker = suffix.LastIndexOf(Uel, StringComparison.Ordinal);
                }
                int end = suffix.TrimEnd(' ', '\t', '\r', '\n').Length;
                if (end > 0 && suffix[end-1] == (char)4) end--;
                else end = suffix.Length;
                long length = tail + end - start;
                if (length < 4) throw new InvalidDataException("PostScript データが短すぎます。");
                if (start > 0)
                {
                    long offset = 0;
                    while (offset < length)
                    {
                        file.Position = start + offset;
                        int read = file.Read(buffer, 0, (int)Math.Min(buffer.Length, length - offset));
                        if (read == 0) throw new EndOfStreamException();
                        file.Position = offset;
                        file.Write(buffer, 0, read);
                        offset += read;
                    }
                }
                file.SetLength(length);
                return length;
            }
        }
    }

    internal sealed class Receiver
    {
        readonly Settings settings;
        readonly Action<string> log;
        readonly Action<string> dispatch;
        readonly string directory;
        readonly BlockingCollection<string> queue;
        readonly TcpListener listener;
        readonly IPAddress allowed;
        volatile bool stopping;
        volatile TcpClient current;

        internal Receiver(Settings config, string folder, Action<string> print, Action<string> writeLog)
        {
            settings = config;
            directory = folder;
            log = writeLog;
            dispatch = print;
            queue = new BlockingCollection<string>(settings.QueueDepth);
            listener = new TcpListener(IPAddress.Parse(settings.ListenAddress), settings.Port);
            listener.ExclusiveAddressUse = true;
            allowed = IPAddress.Parse(settings.GuestAddress);
        }

        internal int Start()
        {
            Directory.CreateDirectory(directory);
            listener.Start(8);
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        internal void Stop()
        {
            stopping = true;
            listener.Stop();
            TcpClient active = current;
            if (active != null) active.Close();
        }

        void Remove(string file)
        {
            try { File.Delete(file); }
            catch (Exception e) { log("CLEANUP " + file + " " + e.Message); }
        }

        void Worker()
        {
            foreach (string file in queue.GetConsumingEnumerable())
            {
                string id = Path.GetFileName(file);
                try
                {
                    dispatch(file);
                    log("OK " + id);
                }
                catch (Exception e) { log("FAILED " + id + " " + e.Message); }
                finally { Remove(file); }
            }
        }

        internal void Run()
        {
            var worker = new Thread(Worker);
            worker.Start();
            try
            {
                while (!stopping)
                {
                    string path = null;
                    try
                    {
                        // Apply TCP backpressure before accepting another job.
                        if (queue.Count >= settings.QueueDepth) { Thread.Sleep(100); continue; }
                        using (var client = listener.AcceptTcpClient())
                        {
                            current = client;
                            if (stopping) break;
                            var remote = (IPEndPoint)client.Client.RemoteEndPoint;
                            if (!allowed.Equals(remote.Address))
                            {
                                log("DENIED " + remote.Address);
                                continue;
                            }
                            path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".ps");
                            long bytes = PostScript.Receive(client, path, settings.MaxJobMiB * 1048576L,
                                settings.IdleSeconds * 1000, settings.ReceiveSeconds * 1000);
                            if (bytes == 0 || stopping) continue;
                            log("RECEIVED " + Path.GetFileName(path) + " " + bytes + " bytes");
                            queue.Add(path);
                            path = null;
                        }
                    }
                    catch (Exception e)
                    {
                        if (!stopping) { log("REJECTED " + e.Message); Thread.Sleep(100); }
                    }
                    finally
                    {
                        current = null;
                        if (path != null) Remove(path);
                    }
                }
            }
            finally
            {
                listener.Stop();
                queue.CompleteAdding();
                worker.Join();
                queue.Dispose();
            }
        }
    }
}
