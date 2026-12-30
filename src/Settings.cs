using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace XpPrintProxy
{
    [DataContract]
    internal sealed class Settings
    {
        [DataMember(Order=1, IsRequired=true)] public string ListenAddress;
        [DataMember(Order=2, IsRequired=true)] public string GuestAddress;
        [DataMember(Order=3, IsRequired=true)] public int Port = 9100;
        [DataMember(Order=4, IsRequired=true)] public string Printer;
        [DataMember(Order=5, IsRequired=true)] public string Ghostscript;
        [DataMember(Order=6, IsRequired=true)] public int MaxJobMiB = 64;
        [DataMember(Order=7, IsRequired=true)] public int QueueDepth = 4;
        [DataMember(Order=8, IsRequired=true)] public int IdleSeconds = 30;
        [DataMember(Order=9, IsRequired=true)] public int ReceiveSeconds = 300;
        [DataMember(Order=10, IsRequired=true)] public int PrintSeconds = 180;

        public static readonly string Home = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XpPrintProxy");
        public static readonly string Config = Path.Combine(Home, "settings.json");

        public static Settings Load(string file)
        {
            using (var stream = File.OpenRead(file))
                return (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(stream);
        }

        public void Save(string file)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                using (var json = JsonReaderWriterFactory.CreateJsonWriter(stream, System.Text.Encoding.UTF8, false, true))
                    new DataContractJsonSerializer(typeof(Settings)).WriteObject(json, this);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { File.Delete(temp); }
        }

        internal static bool IsPrivate(IPAddress ip)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168);
        }

        public void Validate()
        {
            IPAddress host, guest;
            if (!IPAddress.TryParse(ListenAddress, out host) || !IPAddress.TryParse(GuestAddress, out guest)
                || !IsPrivate(host) || !IsPrivate(guest) || host.Equals(guest)
                || host.ToString() != ListenAddress || guest.ToString() != GuestAddress)
                throw new InvalidDataException("ホストと XP に異なるプライベート IPv4 アドレスを指定してください。");
            if (Port < 1024 || Port > 65535 || MaxJobMiB < 1 || MaxJobMiB > 256 ||
                QueueDepth < 1 || QueueDepth > 16 || IdleSeconds < 1 || IdleSeconds > 300 ||
                ReceiveSeconds < IdleSeconds || ReceiveSeconds > 1800 || PrintSeconds < 1 || PrintSeconds > 1800)
                throw new InvalidDataException("設定値が範囲外です。README を確認してください。");
            if (String.IsNullOrWhiteSpace(Printer) || Printer.Any(Char.IsControl)
                || Printer.IndexOfAny(new char[] {'"', '%'}) >= 0 || Printer.EndsWith("\\"))
                throw new InvalidDataException("プリンター名が無効です。引用符と % は使えません。");
            if (String.IsNullOrWhiteSpace(Ghostscript) || Ghostscript.Length < 4 ||
                Ghostscript.Substring(1, 2) != @":\" ||
                !String.Equals(Path.GetFileName(Ghostscript), "gswin64c.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("gswin64c.exe のローカル絶対パスを指定してください。");
        }

        public void CheckInterface()
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (!nic.GetIPProperties().UnicastAddresses.Any(a => a.Address.ToString() == ListenAddress)) continue;
                if (nic.Description.IndexOf("VMware", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nic.Name.IndexOf("VMnet", StringComparison.OrdinalIgnoreCase) >= 0) return;
            }
            throw new InvalidOperationException("指定した VMware NIC が見つかりません。VMnet と IPv4 設定を確認してください。");
        }

        public void CheckPrinter()
        {
            if (!File.Exists(Ghostscript)) throw new FileNotFoundException("Ghostscript が見つかりません。 " + Ghostscript);
            if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(Printer, StringComparer.Ordinal))
                throw new InvalidOperationException("印刷先が見つかりません。再設定してください。 " + Printer);
        }

        static string Choose(string label, string[] items, bool manual)
        {
            Console.WriteLine("\n" + label);
            if (items.Length == 0 && !manual) throw new InvalidOperationException("選択候補がありません。");
            for (int i = 0; i < items.Length; i++) Console.WriteLine("  {0}. {1}", i+1, items[i]);
            Console.Write(manual ? "番号または絶対パス > " : "番号 > ");
            string value = (Console.ReadLine() ?? "").Trim().Trim('"');
            int n;
            if (Int32.TryParse(value, out n) && n > 0 && n <= items.Length) return items[n-1];
            if (manual) return value;
            throw new ArgumentException("選択番号が無効です。");
        }

        public static void Setup()
        {
            var s = new Settings();
            var hosts = new List<string>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.Description.IndexOf("VMware", StringComparison.OrdinalIgnoreCase) < 0 &&
                    nic.Name.IndexOf("VMnet", StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (var a in nic.GetIPProperties().UnicastAddresses)
                    if (IsPrivate(a.Address))
                        hosts.Add(a.Address + "  " + nic.Name + "  " + nic.Description);
            }
            s.ListenAddress = Choose("Windows 11 のホストオンリー NIC を選択（通常は VMnet1）。物理 LAN は選ばないでください。",
                hosts.ToArray(), false).Split(' ')[0];
            Console.Write("XP のホストオンリー IPv4 アドレス > ");
            s.GuestAddress = (Console.ReadLine() ?? "").Trim();
            s.Printer = Choose("Windows 11 の実プリンターを選択", PrinterSettings.InstalledPrinters.Cast<string>().ToArray(), false);
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "gs");
            var engines = Directory.Exists(path) ? Directory.GetDirectories(path, "gs*")
                .Select(dir => Path.Combine(dir, "bin", "gswin64c.exe")).Where(File.Exists).OrderByDescending(f => f).ToArray()
                : new string[0];
            s.Ghostscript = Choose("公式版 Ghostscript の gswin64c.exe を選択", engines, true);
            s.Validate();
            s.CheckInterface();
            s.CheckPrinter();
            Console.WriteLine("\n{0}:{1}  <-  {2}  /  {3}", s.ListenAddress, s.Port, s.GuestAddress, s.Printer);
            Console.Write("この内容で設定を保存しますか？ [y/N] ");
            if (!String.Equals(Console.ReadLine(), "y", StringComparison.OrdinalIgnoreCase)) return;
            s.Save(Config);
            Console.WriteLine("保存しました。 " + Config);
        }
    }
}
