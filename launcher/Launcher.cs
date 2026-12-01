// The launcher: one window for everything a player sets before the title starts.
//
//  - asks once for the folder of the player's own copy of the title (a folder is enough: the
//    executable in it is found);
//  - settings: resolution and console profile, DLSS, frame generation, display mode, the card's
//    memory limit, texture loading, frame-rate target, priority, log, further switches;
//  - before the title starts, behind a loading screen: the title's shaders are translated (once
//    per build of the layer and set of switches) and the pipelines earlier runs asked for are
//    compiled, with the very switches of the run;
//  - starts the title, makes its window what "Display" says, and stays in the background:
//    F1 while playing opens the settings (each marked "at once" or "after restart"), with
//    "Reiniciar o jogo" and "Fechar o jogo";
//  - makes a desktop shortcut on the first start.
//
// It only starts victory.exe (beside it) with environment switches; nothing of the title is in
// it. Settings: %LOCALAPPDATA%\FoxHound-RTX4060\launcher.ini. Logs are in the same data directory.
//
// Built by scripts\build-launcher.ps1 with the C# compiler of the .NET Framework that every
// Windows 10/11 has (C# 5: no newer syntax here).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("IVlime-1.0")]
[assembly: AssemblyProduct("IVlime-1.0")]
[assembly: AssemblyDescription("Interface do IVlime para iniciar e configurar o jogo")]
[assembly: AssemblyCompany("readmet3xt-lab")]
[assembly: AssemblyCopyright("GPL-3.0-or-later")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Foxhound
{
    // The launcher reads no keys, changes no other program's window and starts no system tools: the
    // game's own window tells it of F1 and F2 (VICTORY_LAUNCHER_KEYS) and takes its display mode itself
    // (VICTORY_DISPLAY). Those things, done from outside the game, made antivirus programs flag it.
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        // 40: PF_AVX2_INSTRUCTIONS_AVAILABLE (the published layer is built for x86-64-v3).
        [DllImport("kernel32.dll")] public static extern bool IsProcessorFeaturePresent(uint feature);
        [DllImport("dxgi.dll")] public static extern int CreateDXGIFactory1([In] ref Guid iid, out IDxgiFactory1 factory);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetShortPathName(string path, StringBuilder result, int capacity);

        public static string DriverPath(string path)
        {
            // The Windows vkd3d build uses narrow strings for its disk cache.
            StringBuilder shortPath = new StringBuilder(32768);
            uint length = GetShortPathName(path, shortPath, shortPath.Capacity);
            return length > 0 && length < shortPath.Capacity ? shortPath.ToString() : path;
        }
    }

    // DXGI's list of graphics adapters (only the calls the card choice makes; the others hold their
    // places in the interfaces' tables).
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("29038f61-3839-4626-91fd-086879011a05")]
    interface IDxgiAdapter1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
        [PreserveSig] int GetDesc1(out DxgiAdapterDesc1 desc);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
    interface IDxgiFactory1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(uint index, out IDxgiAdapter1 adapter);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLinkObject { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    // launcher.ini: key=value lines; in a value a line break is written as \n, a backslash as two.
    class Store
    {
        public static readonly string Dir = ResolveDir();
        static string ResolveDir()
        {
            string isolated = Environment.GetEnvironmentVariable("IVLIME_HOME");
            return string.IsNullOrWhiteSpace(isolated)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FoxHound-RTX4060")
                : Path.GetFullPath(isolated);
        }
        public static readonly string LogDir = Path.Combine(Dir, "logs");
        readonly Dictionary<string, string> values = new Dictionary<string, string>();
        static string File_ { get { return Path.Combine(Dir, "launcher.ini"); } }

        public static Store Load()
        {
            Store s = new Store();
            try
            {
                foreach (string line in File.ReadAllLines(File_, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) s.values[line.Substring(0, eq)] = Unescape(line.Substring(eq + 1));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        // \\ is a backslash, \n a line break (a path may hold "\n" itself).
        static string Unescape(string v)
        {
            StringBuilder b = new StringBuilder(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length) { i++; b.Append(v[i] == 'n' ? '\n' : v[i]); }
                else b.Append(v[i]);
            }
            return b.ToString();
        }

        public string Get(string key, string otherwise)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : otherwise;
        }

        public bool Has(string key) { return values.ContainsKey(key); }

        public void Set(string key, string value) { values[key] = value ?? ""; }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> p in values) lines.Add(p.Key + "=" + p.Value.Replace("\r", "").Replace("\\", "\\\\").Replace("\n", "\\n"));
                lines.Sort(StringComparer.Ordinal);
                File.WriteAllLines(File_, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Whether Windows can give programs the memory the game needs: RAM and page file together (the
    // commit limit). While the game runs the test PC commits about 48 GB in all (31 GB of RAM, the rest
    // in its page file); past the limit allocations fail and the title stops ("Failed to allocate ...").
    // A page file whose size Windows manages grows as needed: no warning then.
    static class MemoryCheck
    {
        [StructLayout(LayoutKind.Sequential)]
        class Status
        {
            public uint Length = 64;
            public uint Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] Status s);

        // RAM and page file at least, in GB.
        const double Needed = 52;

        // The PC's RAM in GB (0: not known).
        public static double RamGb()
        {
            Status s = new Status();
            return GlobalMemoryStatusEx(s) ? s.TotalPhys / 1073741824.0 : 0;
        }

        public static int CompileJobs(int threads)
        {
            Status s = new Status();
            if (!GlobalMemoryStatusEx(s)) return Math.Max(1, threads / 2);
            int availableGiB = (int)(s.AvailPhys / 1073741824UL);
            return Math.Max(1, Math.Min(threads, availableGiB - 2));
        }

        // Null when there is enough, else the warning's text.
        public static string Warning()
        {
            Status s = new Status();
            if (!GlobalMemoryStatusEx(s)) return null;
            double ram = s.TotalPhys / 1073741824.0;
            double most = MostPageFileGb();
            if (most < 0) return ManagedWarning(s, ram);
            if (ram + most >= Needed) return null;
            string file = most == 0 ? "no page file" : string.Format("a page file of at most {0:0} GB", most);
            return string.Format(
                "Windows can give programs at most {0:0} GB of memory on this PC: {1:0} GB of RAM and {2}.\n\n" +
                "While the game runs, the test PC uses about 48 GB of it. When Windows runs out, the game stops, often with \"Failed to allocate\".\n\n" +
                "Fix: Start, type \"View advanced system settings\", then Performance: Settings, Advanced, Virtual memory: Change. Tick \"Automatically manage paging file size for all drives\" (or set a maximum of at least {3:0} MB), then restart Windows.\n\n" +
                "Play anyway?",
                ram + most, ram, file, Math.Ceiling(Needed - ram) * 1024);
        }

        // For a page file whose size Windows manages: null when it can grow far enough, else the
        // warning's text. Windows grows such a file only as far as the drive's free space and its own
        // cap (three times the RAM or 4 GB, at most an eighth of the drive) let it. Issue #9: a PC with
        // 32 GB of RAM stood at a limit of 35 GB, 3.3 GB of it left, when the title stopped with
        // "Failed to allocate upload buffer" as its world loaded.
        static string ManagedWarning(Status s, double ram)
        {
            // (The commit limit less the RAM: the page files' present size.)
            return ManagedWarning(PagingFiles(), ram, Math.Max(0, (s.TotalPageFile - s.TotalPhys) / 1073741824.0), DriveGb);
        }

        // A drive's free space and size in GB, null when they cannot be read.
        static double[] DriveGb(string drive)
        {
            try
            {
                DriveInfo info = new DriveInfo(drive);
                return new double[] { info.AvailableFreeSpace / 1073741824.0, info.TotalSize / 1073741824.0 };
            }
            catch (Exception) { return null; }
        }

        // ManagedWarning for the page file entries `files`, `ram` and `now` GB of RAM and page files,
        // and drives as `readDrive` reads them (free space, size).
        static string ManagedWarning(string[] files, double ram, double now, Func<string, double[]> readDrive)
        {
            if (files == null) return null;
            List<string> drives = new List<string>();
            foreach (string f in files)
            {
                string[] p = f.Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                long min = 0, max = 0;
                bool managed = p[0].StartsWith("?") || p.Length < 3
                    || (long.TryParse(p[1], out min) && long.TryParse(p[2], out max) && min == 0 && max == 0);
                if (!managed) return null;                                  // fixed and managed together: not judged
                if (!p[0].StartsWith("?") && (p[0].Length < 2 || p[0][1] != ':')) return null;
                string drive = p[0].StartsWith("?") ? (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") : p[0].Substring(0, 2);
                if (!drives.Contains(drive.ToUpperInvariant())) drives.Add(drive.ToUpperInvariant());
            }
            if (drives.Count == 0) return null;
            double free = 0, cap = 0;
            foreach (string d in drives)
            {
                double[] gb = readDrive(d);
                if (gb == null) return null;
                free += gb[0];
                cap += Math.Min(Math.Max(3 * ram, 4), gb[1] / 8);
            }
            double reach = ram + Math.Min(now + free, cap);
            if (reach >= Needed) return null;
            string where = string.Join(", ", drives.ToArray());
            // (Space freed helps only while Windows' own cap is far enough off.)
            bool byDisk = now + free < cap && ram + cap >= Needed;
            return string.Format(
                "Windows manages the page file's size, but it can grow only so far: Windows can give programs at most about {0:0} GB of memory on this PC ({1:0} GB of RAM, a page file of {2:0} GB now on {3}, {4}).\n\n" +
                "While the game runs, the test PC uses about 48 GB of it. When Windows runs out, the game stops, often with \"Failed to allocate\".\n\n" +
                "Fix: {5}, then restart Windows.\n\n" +
                "Play anyway?",
                reach, ram, now, where,
                byDisk ? string.Format("{0:0} GB free there", free) : string.Format("Windows grows it to at most {0:0} GB there", cap),
                byDisk
                    ? string.Format("free at least {0:0} GB on {1}, or put the page file on a drive with more free space (Start, type \"View advanced system settings\", then Performance: Settings, Advanced, Virtual memory: Change)", Math.Ceiling(Needed - reach), where)
                    : string.Format("set a page file of a fixed size instead (Start, type \"View advanced system settings\", then Performance: Settings, Advanced, Virtual memory: Change; untick \"Automatically manage\", choose \"Custom size\" with a maximum of at least {0:0} MB)", Math.Ceiling(Needed - ram) * 1024));
        }

        // The registry's page file entries ("path min max" in MB), null when they cannot be read.
        static string[] PagingFiles()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"))
                {
                    return k == null ? null : k.GetValue("PagingFiles") as string[];
                }
            }
            catch (Exception) { return null; }
        }

        // The most the page files may grow to, in GB: -1 when Windows manages a size (it grows as
        // needed, ManagedWarning) or the setting cannot be read.
        static double MostPageFileGb()
        {
            string[] files = PagingFiles();
            if (files == null) return -1;
            double sum = 0;
            foreach (string f in files)
            {
                string[] p = f.Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                if (p[0].StartsWith("?") || p.Length < 3) return -1;    // managed by Windows
                long min, max;
                if (!long.TryParse(p[1], out min) || !long.TryParse(p[2], out max)) return -1;
                if (min == 0 && max == 0) return -1;                    // "System managed size"
                sum += max / 1024.0;
            }
            return sum;                                                 // 0: no page file
        }
    }

    // The graphics card a run uses, by the layer's rule: the first hardware adapter whose name holds
    // VICTORY_ADAPTER (a further switch or the environment), else the one with the most memory of its own.
    // The choice is DXGI's: the registry's figure for an integrated GPU can be larger than a graphics
    // card's (issue #14). The size is the registry's for the chosen card where it has one.
    class Card
    {
        public string Name = "";
        public double Gb;   // 0: not found
        public bool Nvidia { get { return Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0; } }
        // "NVIDIA GeForce RTX 3070 Ti Laptop GPU": series 30, model 70, Ti, laptop. Only GeForce names count:
        // "Quadro RTX 5000" (a Turing card) and "RTX 2000 Ada" are not series 50 or 20. 0: not a GeForce RTX.
        Match Geforce { get { return Regex.Match(Name, @"GeForce\s+RTX\s*(\d\d)(\d\d)\s*(Ti|SUPER)?", RegexOptions.IgnoreCase); } }
        public int Series { get { Match m = Geforce; return Nvidia && m.Success ? int.Parse(m.Groups[1].Value) : 0; } }
        public int Model { get { Match m = Geforce; return Nvidia && m.Success ? int.Parse(m.Groups[2].Value) : 0; } }
        public bool TiOrSuper { get { return Geforce.Groups[3].Success; } }
        public bool Laptop { get { return Name.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) >= 0 || Name.IndexOf("Mobile", StringComparison.OrdinalIgnoreCase) >= 0; } }
        // DLSS Frame Generation: GeForce RTX 40 and later; Multi Frame Generation (3x, 4x): RTX 50.
        public bool DlssFrameGen { get { return Series >= 40; } }
        public bool Rtx50 { get { return Series == 50; } }
        public bool Desktop4060 { get { return Series == 40 && Model == 60 && !TiOrSuper && !Laptop; } }

        // How much the card can draw, as a class: 0 entry (RTX 3050, 3060, 2060, 2070, 4050, 4060, 5050),
        // 1 middle (3060 Ti, 3070, 2080, 4060 Ti, 5060), 2 upper (3080 and up, 4070 and up, 5070 and up);
        // a laptop's one lower. -1: not a GeForce RTX (another vendor, or unknown). A rule of thumb from the
        // cards' relative speed, not measured with this layer.
        public int Class
        {
            get
            {
                int series = Series, model = Model;
                if (series == 0) return -1;
                int c;
                if (series == 20) c = model >= 80 ? 1 : 0;
                else if (series == 30) c = model >= 80 ? 2 : model >= 70 || (model == 60 && TiOrSuper) ? 1 : 0;
                else c = model >= 70 ? 2 : model >= 60 && (series >= 50 || TiOrSuper) ? 1 : 0;
                return Laptop ? Math.Max(0, c - 1) : c;
            }
        }
        public bool Amd { get { return Name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || Name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0; } }

        public static Card Detect()
        {
            string named = Environment.GetEnvironmentVariable("VICTORY_ADAPTER") ?? "";
            foreach (string raw in Store.Load().Get("extra", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                if (key == "VICTORY_ADAPTER" || key == "ADAPTER") named = line.Substring(eq + 1).Trim();
            }
            named = named.Trim();
            Card best = new Card();
            try
            {
                Guid iid = typeof(IDxgiFactory1).GUID;
                IDxgiFactory1 factory;
                if (Native.CreateDXGIFactory1(ref iid, out factory) == 0 && factory != null)
                {
                    long most = -1;
                    for (uint i = 0; i < 64; i++)
                    {
                        IDxgiAdapter1 a;
                        if (factory.EnumAdapters1(i, out a) != 0 || a == null) break;
                        DxgiAdapterDesc1 d;
                        int hr = a.GetDesc1(out d);
                        Marshal.ReleaseComObject(a);
                        if (hr != 0 || (d.Flags & 2) != 0) continue;   // 2: the software adapter
                        long own = (long)d.DedicatedVideoMemory.ToUInt64();
                        string name = (d.Description ?? "").Trim();
                        if (named.Length > 0 && name.IndexOf(named, StringComparison.OrdinalIgnoreCase) >= 0) { best.Name = name; best.Gb = own / 1073741824.0; break; }
                        if (own > most) { most = own; best.Name = name; best.Gb = own / 1073741824.0; }
                    }
                    Marshal.ReleaseComObject(factory);
                }
            }
            catch (Exception) { }
            if (best.Name.Length == 0) return FromRegistry(null);
            Card listed = FromRegistry(best.Name);
            if (listed.Gb > 0) best.Gb = listed.Gb;
            return best;
        }

        // The registry's cards: the one named (null: the one with the most memory).
        static Card FromRegistry(string only)
        {
            Card best = new Card();
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return best;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey k = cls.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                object size = k.GetValue("HardwareInformation.qwMemorySize");
                                object name = k.GetValue("DriverDesc");
                                if (size == null || name == null) continue;
                                if (only != null && !string.Equals(name.ToString().Trim(), only, StringComparison.OrdinalIgnoreCase)) continue;
                                double gb = Convert.ToInt64(size) / 1073741824.0;
                                if (gb > best.Gb) { best.Gb = gb; best.Name = name.ToString(); }
                            }
                        }
                        catch (Exception) { }   // subkeys this user may not open
                    }
                }
            }
            catch (Exception) { }
            return best;
        }
    }

    class Opt
    {
        public string Key, Label, Otherwise, Hint;
        public string[] Values, Names;
        public bool Live;   // takes effect at once, in a running game
        public Opt(string key, string label, bool live, string otherwise, string[] values, string[] names, string hint)
        {
            Key = key; Label = label; Live = live; Otherwise = otherwise; Values = values; Names = names; Hint = hint;
        }
    }

    static class Settings
    {
        public static bool IsGraphics(Opt option)
        {
            return "|backend|resolution|display|fps|textures|vram|dlss|fsr|framegen|raytracing|ambient|reflections|".Contains("|" + option.Key + "|");
        }

        public static Opt[] Options(Card card)
        {
            string gpu = card.Gb > 0 ? string.Format("{0:0.#} GB disponíveis na placa", card.Gb) : "estimativa do Windows";
            return new Opt[] {
                new Opt("backend", "API gráfica", false, "d3d12",
                    new[] { "d3d12", "vulkan" }, new[] { "DirectX 12", "Vulkan (experimental)" },
                    "Vulkan usa vkd3d-proton e DXVK da pasta vulkan-runtime. A mudança vale na próxima inicialização."),
                new Opt("resolution", "Resolução", false, "1440",
                    new[] { "720", "900", "1080", "1440", "4k" },
                    new[] { "720p · 1280 × 720", "900p · 1600 × 900", "1080p · Series S", "1440p · Series X", "4K · Series X" },
                    "720p e 900p reduzem os buffers de imagem do perfil Series X. O modo 1080p usa o perfil Series S."),
                new Opt("display", "Modo de janela", false, "fullscreen",
                    new[] { "fullscreen", "borderless", "windowed" },
                    new[] { "Tela cheia sem bordas", "Janela sem bordas", "Janela com barra de título e FPS" },
                    "Escolha como a janela do jogo aparece."),
                new Opt("fps", "Taxa de quadros", false, "title",
                    new[] { "title", "40", "60" }, new[] { "30 FPS · padrão", "40 FPS · experimental", "60 FPS · experimental" },
                    "Define a meta de FPS renderizado. A geração de quadros, quando ativa, aumenta o FPS exibido."),
                new Opt("textures", "Texturas", false, "auto",
                    new[] { "auto", "sharp", "ondemand" }, new[] { "Automático", "Detalhe completo", "Detalhe sob demanda" },
                    "O detalhe sob demanda usa menos VRAM. Texturas podem levar mais tempo para carregar."),
                new Opt("vram", "Limite de VRAM", false, "auto",
                    new[] { "auto", "6", "8", "10", "12", "16", "20", "24" },
                    new[] { "Automático · " + gpu, "6 GB", "8 GB", "10 GB", "12 GB", "16 GB", "20 GB", "24 GB" },
                    "No modo automático, o launcher usa o orçamento informado pelo Windows."),
                new Opt("dlss", "DLSS", false, "off",
                    new[] { "off", "dlaa", "quality", "balanced", "performance" },
                    new[] { "Desligado", "DLAA · resolução nativa", "Qualidade", "Equilibrado", "Desempenho" },
                    "No DirectX 12, o DLSS precisa de uma GPU NVIDIA RTX e da pasta NVIDIA Streamline."),
                new Opt("fsr", "FSR do jogo", false, "off",
                    new[] { "off", "quality", "balanced", "performance" },
                    new[] { "Desligado", "Qualidade · experimental", "Equilibrado · experimental", "Desempenho · experimental" },
                    "Upscaling FidelityFX do próprio jogo, sem Streamline. Indisponível em 720p e 900p ou enquanto o DLSS estiver ligado."),
                new Opt("framegen", "Geração de quadros", false, "0",
                    card.Rtx50 ? new[] { "0", "1", "3", "4" } : new[] { "0", "1" },
                    card.Rtx50 ? new[] { "Desligada", "2×", "3× · experimental", "4× · experimental" }
                               : new[] { "Desligada", "2× · RTX 40 ou posterior" },
                    "Precisa de DLSS ativo e do agendamento de GPU acelerado por hardware no Windows."),
                new Opt("raytracing", "Ray tracing", false, "off",
                    new[] { "off", "on" }, new[] { "Desligado · luz estimada (recomendado)", "Ligado · experimental, muito pesado" },
                    "O ray tracing do jogo roda como shaders traduzidos: ligado, custa cerca de 40 ms a mais por quadro (medido numa RX 7900 XTX) e ainda tem falhas. Desligado, uma estimativa da luz indireta ocupa o lugar dele quase sem custo."),
                new Opt("ambient", "Luz indireta", false, "0.8",
                    new[] { "0.6", "0.8", "1.0", "1.3", "1.6", "constant:0.5" }, new[] { "0,6 · mais escuro", "0,8 · padrão", "1,0", "1,3", "1,6 · mais claro", "Constante · mais leve" },
                    "Ajusta a intensidade estimada da iluminação indireta em interiores e sombras. \"Constante\" usa a mesma luz em todo lugar e pula os passes que a estimam: mais leve, menos fiel."),
                new Opt("reflections", "Reflexos estimados", false, "1",
                    new[] { "1", "0" }, new[] { "Ligados · padrão", "Desligados · mais leve" },
                    "Onde os raios de reflexo não acham nada, usa a estimativa de luz no lugar do céu. Desligados, interiores podem refletir o céu, e um passe a menos roda por quadro."),
                new Opt("profile", "Perfil de save", false, "1",
                    new[] { "1", "2", "3", "4" }, new[] { "Perfil 1", "Perfil 2", "Perfil 3", "Perfil 4" },
                    "Cada perfil guarda seu próprio progresso no diretório de dados do IVlime."),
                new Opt("priority", "Prioridade", true, "auto",
                    new[] { "auto", "normal", "above", "high" }, new[] { "Automática · acima da normal", "Normal", "Acima da normal", "Alta" },
                    "Define a prioridade do jogo para o Windows. A automática é a testada: o runtime sobe para acima da normal."),
                new Opt("pipewait", "Espera por pipelines", false, "100",
                    new[] { "500", "100", "16" },
                    new[] { "Completa · até 500 ms por quadro", "Equilibrada · até 100 ms", "Fluida · até 16 ms" },
                    "Quanto um quadro espera por pipelines ainda em compilação. Menos espera dá menos travadas na primeira vez que uma cena aparece, mas objetos podem surgir um instante depois. Passes de tela inteira esperam sempre."),
                new Opt("texstage", "Carga de texturas", false, "16",
                    new[] { "8", "16", "32" },
                    new[] { "Suave · até 8 ms por quadro", "Padrão · até 16 ms por quadro", "Rápida · até 32 ms por quadro" },
                    "Quanto de cada quadro vai para preparar e enviar texturas novas. Suave dá quadros mais estáveis em CPUs mais fracas, e as texturas chegam um pouco depois; Rápida carrega antes, com quadros mais longos ao entrar numa cena."),
                new Opt("audit", "Auditoria de pipelines", false, "0",
                    new[] { "0", "1" }, new[] { "Desligada", "Registrar cobertura e tempo de quadro" },
                    "Registra pipelines solicitados e confirma a conclusão das listas de comandos na GPU."),
                new Opt("build", "Versão do runtime", false, "release",
                    new[] { "release", "diag" }, new[] { "Padrão", "Diagnóstico · captura com F2" },
                    "O modo diagnóstico precisa de victory-diag.exe ao lado do launcher."),
                new Opt("log", "Nível de log", false, "full",
                    new[] { "full", "warn" }, new[] { "Completo", "Somente avisos" },
                    "A pasta de logs guarda registros recentes do jogo e da preparação de shaders."),
            };
        }

        // The switch set tested on an RTX 4070 SUPER (see scripts\play-foxhound.ps1 for what each is).
        static readonly string[] Base = {
            "VICTORY_THIN=1", "VICTORY_JOIN_PARTS=8", "VICTORY_RELAY=2", "VICTORY_RELAY_COPY=1", "VICTORY_WIDE_BACK=1",
            "VICTORY_CARD_REHASH_RUNS=1", "VICTORY_JOIN_COPIES=1", "VICTORY_CARD_STEPS=2", "VICTORY_CARD_AWAKE=1",
            "VICTORY_CARD_BUFFERS_MIN_KB=64", "VICTORY_INDIRECT_WINDOW=1", "VICTORY_INDIRECT_BATCH=2", "VICTORY_UPLOAD_AHEAD=1",
            "VICTORY_SHOW_AFTER=1", "VICTORY_MAP_THREADS=1", "VICTORY_WC_NO_BACK=1", "VICTORY_WC_NO_BACK_MIN_KB=1024",
            "VICTORY_SOFT_VIEWS=copies", "VICTORY_TEXTURE_POOL=1", "VICTORY_RIPE_BLOCKS=0", "VICTORY_TEXTURE_NO_WAIT=1",
            "VICTORY_TEXTURE_CATCHUP=0", "VICTORY_TEXTURE_STAGE_MS=16", "VICTORY_LEVELS_ON_DEMAND=0", "VICTORY_PRELUDE_UPLOADS=1",
            "VICTORY_SHOW_NEW_LATER=1", "VICTORY_POOL_SMALL=0", "VICTORY_TABLED_REREAD=1", "VICTORY_QUEUE_HOST_TEXTURES=0",
            // A frame's texture passes within 8 ms together; helpers woken at each submission's start (PR #13).
            "VICTORY_TEXSPK_PASS_MS=8", "VICTORY_PASSES_HOT=1",
            // Write faults open guarded blocks without the guards' lock (issue #8): the title's threads
            // waited 13-17 ms a frame for it; frame time 2-3 % lower (runs mem5/mem6).
            "VICTORY_FAULT_UNLOCKED=1",
            // Stores of the title's into guarded memory done beside the guard, and blocks written again and again
            // left open for 50 ms (session opt1, 2026-11-28, 34 A/B phases: waits for the guards 8.7 -> 2.5 ms a
            // frame, changes of protection 14.3 -> 8.7 ms; on in every short launch after it, no fault seen).
            "VICTORY_STORE_BESIDE=1", "VICTORY_GUARD_HOT=50",
            "VICTORY_HEAP_SYNC_FIRST=1", "VICTORY_SYNC_IN_PLACE=1", "VICTORY_SPANS_QUICK=1", "VICTORY_SYNC_FINE=1",
            "VICTORY_HEAP_SYNC_AT_SUBMIT=1", "VICTORY_HELPER_PRIORITY=1", "VICTORY_AMBIENT=0.8", "VICTORY_AMBIENT_AIR=1.5",
            "VICTORY_AMBIENT_SPECULAR=1", "VICTORY_EARLY_DEPTH=1", "VICTORY_LEAVE_OUT=02384a60fda6f2d0,731a39171b568298",
            "VICTORY_PIPELINE_BOOK=1",
        };

        // Switches that do not change a shader's translation: left out of the stamp that decides
        // whether the shaders are gone through again.
        public static readonly string[] NotOfShaders = {
            "VICTORY_DLSS", "VICTORY_DLSS_MODE", "VICTORY_FRAMEGEN", "VICTORY_STREAMLINE_DIR", "VICTORY_VRAM_BUDGET_MB",
            "VICTORY_FRAME_INTERVAL_MS", "VICTORY_RECORD", "VICTORY_LOG", "VICTORY_GAME_DIR", "VICTORY_LEVELS_ON_DEMAND", "VICTORY_RIPE_BLOCKS",
            "VICTORY_AMBIENT", "VICTORY_AMBIENT_AIR", "VICTORY_AMBIENT_SPECULAR", "VICTORY_DISPLAY", "VICTORY_LAUNCHER_KEYS", "VICTORY_CONTROLS_FILE",
            "VICTORY_PLACED_ORDER", "VICTORY_FRAMEGEN_FRAMES", "VICTORY_DATA_DIR", "VICTORY_GAMERTAG",
            "VICTORY_PIPELINE_AUDIT", "DXVK_LOG_PATH", "VKD3D_SHADER_CACHE_PATH",
            "VICTORY_PROCESS_PRIORITY", "VICTORY_FSR_PATH", "VICTORY_PIPELINE_WAIT_MS", "VICTORY_BVH_BUILDER",
            "VICTORY_TEXTURE_STAGE_MS",
            "VICTORY_OUTPUT_RESOLUTION",
        };

        public static string Backend(Store s) { return s.Get("backend", "d3d12") == "vulkan" ? "vulkan" : "d3d12"; }

        public static bool SeriesS(Store s) { return s.Get("resolution", "1440") == "1080"; }

        public static string LowOutput(Store s)
        {
            switch (s.Get("resolution", "1440"))
            {
                case "720": return "1280x720";
                case "900": return "1600x900";
                default: return null;
            }
        }

        public static readonly string CaptureDir = Path.Combine(Store.Dir, "captures");

        public static bool DiagThere() { return File.Exists(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "victory-diag.exe")); }

        public static bool Diag(Store s) { return s.Get("build", "release") == "diag" && DiagThere(); }

        public static string StreamlineDir(Store s)
        {
            string dir = s.Get("streamline_dir", "");
            return dir.Length > 0 && File.Exists(Path.Combine(dir, "sl.interposer.dll")) ? dir : "";
        }

        // Where the layer keeps its caches unless told otherwise (victory-core's default).
        public static readonly string DefaultCacheDir = Path.Combine(Store.Dir, "cache");

        // The cache folder chosen in the launcher, if it is still there ("": the default).
        public static string CacheDir(Store s)
        {
            string dir = s.Get("cache_dir", "");
            return dir.Length > 0 && Directory.Exists(dir) ? dir : "";
        }

        public static bool DlssUsable(Store s, Card card)
        {
            return Backend(s) == "d3d12" && StreamlineDir(s).Length > 0 && (card.Nvidia || card.Gb == 0);
        }

        public static Dictionary<string, string> Environment_(Store s, Card card)
        {
            Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string kv in Base) { int eq = kv.IndexOf('='); env[kv.Substring(0, eq)] = kv.Substring(eq + 1); }
            string res = s.Get("resolution", "1440");
            if (res == "1440") env["VICTORY_NATIVE_1440P"] = "1";
            string lowOutput = LowOutput(s);
            if (lowOutput != null) env["VICTORY_OUTPUT_RESOLUTION"] = lowOutput;
            string dlss = s.Get("dlss", "off");
            if (dlss != "off" && DlssUsable(s, card))
            {
                env["VICTORY_DLSS"] = "1";
                env["VICTORY_DLSS_MODE"] = dlss;
                env["VICTORY_STREAMLINE_DIR"] = StreamlineDir(s);
                string fg = s.Get("framegen", "0");
                if (fg == "1" || fg == "3" || fg == "4")
                {
                    env["VICTORY_FRAMEGEN"] = "1";
                    // 3x and 4x: Multi Frame Generation, RTX 50 only (the layer asks no more than the card can).
                    env["VICTORY_FRAMEGEN_FRAMES"] = fg != "1" && card.Rtx50 ? fg : "2";
                }
            }
            // The title's own FidelityFX upscaling at the chosen scale, when DLSS is not in use (no Streamline needed).
            string fsr = s.Get("fsr", "off");
            if (lowOutput == null && !env.ContainsKey("VICTORY_DLSS") && (fsr == "quality" || fsr == "balanced" || fsr == "performance"))
            {
                env["VICTORY_FSR_PATH"] = "1";
                env["VICTORY_DLSS_MODE"] = fsr;
            }
            double limit;
            if (double.TryParse(s.Get("vram", "auto"), out limit)) env["VICTORY_VRAM_BUDGET_MB"] = ((int)(limit * 1024)).ToString();
            string textures = s.Get("textures", "auto");
            // (auto was "on demand under 11 GB" until 2026-11-28: on a 6 GB card it left the opening's textures and
            // models missing, ~19,600 waiting; off, as the layer's default, they load)
            if (textures == "ondemand") env["VICTORY_LEVELS_ON_DEMAND"] = "1";
            env["VICTORY_AMBIENT"] = s.Get("ambient", "0.8");
            env["VICTORY_AMBIENT_SPECULAR"] = s.Get("reflections", "1") == "0" ? "0" : "1";
            // The title's ray tracing: its structure builder runs (the estimate is off then, by itself).
            if (s.Get("raytracing", "off") == "on") env["VICTORY_BVH_BUILDER"] = "1";
            env["VICTORY_DISPLAY"] = s.Get("display", "fullscreen");
            env["VICTORY_LAUNCHER_KEYS"] = "1";
            if (!File.Exists(ControlSet.FilePath)) new ControlSet().Save();
            env["VICTORY_CONTROLS_FILE"] = ControlSet.FilePath;
            string fps = s.Get("fps", "title");
            if (fps == "40") env["VICTORY_FRAME_INTERVAL_MS"] = "25";
            else if (fps == "60") env["VICTORY_FRAME_INTERVAL_MS"] = "16.667";
            // Profiles have their own save directory in this launcher installation.
            string profile = s.Get("profile", "1");
            if (profile == "2" || profile == "3" || profile == "4")
            {
                env["VICTORY_GAMERTAG"] = "Player " + profile;
            }
            // Waiting for pipelines still being made, per frame (the layer's own default is 500 ms).
            string texstage = s.Get("texstage", "16");
            if (texstage == "8" || texstage == "16" || texstage == "32") env["VICTORY_TEXTURE_STAGE_MS"] = texstage;
            string pipewait = s.Get("pipewait", "100");
            if (pipewait == "500" || pipewait == "100" || pipewait == "16") env["VICTORY_PIPELINE_WAIT_MS"] = pipewait;
            // The runtime raises itself to "above normal" at startup unless told to stay as started.
            string priority = s.Get("priority", "auto");
            if (priority == "high" || priority == "normal") env["VICTORY_PROCESS_PRIORITY"] = priority;
            if (s.Get("log", "full") == "warn") env["VICTORY_LOG"] = "warn";
            if (Diag(s)) env["VICTORY_RECORD"] = CaptureDir;
            foreach (string raw in s.Get("extra", "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string name = line.Substring(0, eq).Trim();
                if (!name.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)) name = "VICTORY_" + name;
                env[name.ToUpperInvariant()] = line.Substring(eq + 1).Trim();
            }
            string backend = Backend(s);
            string cache = CacheDir(s);
            env["VICTORY_HOME"] = Store.Dir;
            env["VICTORY_CACHE_DIR"] = Path.Combine(cache.Length > 0 ? cache : DefaultCacheDir, backend);
            env["VICTORY_DATA_DIR"] = Path.Combine(Store.Dir, profile == "2" || profile == "3" || profile == "4" ? "data-profile" + profile : "data");
            if (s.Get("audit", "0") == "1")
            {
                env["VICTORY_PIPELINE_AUDIT"] = "1";
                env["VICTORY_LOG"] = "info";
            }
            if (backend == "vulkan")
            {
                env["VICTORY_DLSS"] = "0";
                env["VICTORY_FRAMEGEN"] = "0";
            }
            return env;
        }

        // The title's executable in a folder (or one folder below it); null: none or several.
        public static string FindExecutable(string folder)
        {
            try
            {
                string found = OneExecutable(folder);
                if (found != null) return found;
                foreach (string sub in Directory.GetDirectories(folder))
                {
                    found = OneExecutable(sub);
                    if (found != null) return found;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        static string OneExecutable(string folder)
        {
            string[] exes;
            try { exes = Directory.GetFiles(folder, "*.exe"); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            if (exes.Length == 1) return exes[0];
            string game = null;
            int games = 0;
            foreach (string e in exes)
                if (Path.GetFileName(e).StartsWith("game", StringComparison.OrdinalIgnoreCase)) { game = e; games++; }
            return games == 1 ? game : null;
        }
    }

    // The "Ajustes recomendados" button: looks at the graphics card (model, memory), the monitor (pixels, refresh
    // rate), the RAM, the processor's threads and Windows' GPU scheduling, and picks the lists' values for the
    // highest frame rate that keeps the picture. Measured on one PC only (RTX 4070 SUPER 12 GB, 1440p, 32 GB,
    // 16 threads): what is chosen for other hardware follows the rules below, not tests, and the window says so.
    static class Recommended
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public short SpecVersion, DriverVersion, Size, DriverExtra;
            public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
            public short LogPixels;
            public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
            public int ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode dm);

        // The primary monitor's mode in real pixels (whatever Windows' scaling is) and its refresh rate; zeros: not known.
        public static void Monitor(out int width, out int height, out int hz)
        {
            width = height = hz = 0;
            try
            {
                DevMode dm = new DevMode();
                dm.Size = (short)Marshal.SizeOf(typeof(DevMode));
                if (EnumDisplaySettingsW(null, -1, ref dm)) { width = dm.PelsWidth; height = dm.PelsHeight; hz = dm.DisplayFrequency; }
            }
            catch (Exception) { }
        }

        // Windows' hardware-accelerated GPU scheduling, which DLSS Frame Generation needs: 1 on, 0 off, -1 not known.
        public static int GpuScheduling()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    object v = k == null ? null : k.GetValue("HwSchMode");
                    if (v == null) return -1;
                    return Convert.ToInt32(v) == 2 ? 1 : 0;
                }
            }
            catch (Exception) { return -1; }
        }

        // What was found, the values to set (list key, value) in the lists' order, and what the user should know.
        public static List<KeyValuePair<string, string>> For(Store store, Card card, out string found, List<string> notes)
        {
            int width, height, hz;
            Monitor(out width, out height, out hz);
            double ram = MemoryCheck.RamGb();
            int threads = Environment.ProcessorCount;
            found = string.Format("Placa de vídeo: {0}\nMonitor: {1}\nRAM: {2}\nCPU: {3} threads",
                card.Gb > 0 ? string.Format("{0}, {1:0.#} GB", card.Name, card.Gb) : "não encontrada",
                width > 0 ? string.Format("{0} x {1}{2}", width, height, hz > 1 ? ", " + hz + " Hz" : "") : "não encontrado",
                // (Windows reports a little less than is installed: 31.2 of 32 GB.)
                ram > 0 ? string.Format("{0:0} GB", Math.Ceiling(ram)) : "não encontrada",
                threads);
            List<KeyValuePair<string, string>> picks = new List<KeyValuePair<string, string>>();
            // The console profile and the output: by the card's memory, then by the monitor.
            string res = store.Get("resolution", "1440");
            if (card.Gb <= 0) notes.Add("Nenhuma placa de vídeo foi encontrada: a resolução fica como está.");
            else if (card.Gb < 11)
            {
                res = "1080";
                notes.Add("O perfil Series S é sugerido para GPUs com menos de 11 GB de VRAM.");
            }
            else if (card.Class == 0)
            {
                // Memory enough for the Series X profile, not the speed (RTX 3060 12 GB, 2060 12 GB).
                res = "1080";
                notes.Add("GPU de entrada com bastante VRAM (como a RTX 3060 de 12 GB): o perfil Series S é sugerido pela velocidade da placa, não pela memória.");
            }
            else if (card.Gb >= 15.5 && height >= 2160 && card.Class != 1)
            {
                res = "4k";
                notes.Add("Monitor 4K e 16 GB ou mais de VRAM: saída em 4K com DLSS Desempenho (cena em 1080p). Não testado no PC de desenvolvimento, que tem monitor 1440p.");
            }
            else
            {
                res = "1440";
                if (height > 0 && height < 1440) notes.Add(string.Format("O monitor é {0} x {1}: a imagem 1440p é ajustada a ele.", width, height));
                else if (height >= 2160) notes.Add("Monitor 4K, mas menos de 16 GB de VRAM: 1440p, ajustado ao monitor.");
            }
            picks.Add(new KeyValuePair<string, string>("resolution", res));
            // DLSS: the scene's size. The processor is the limit on the tested PC, so the sharper modes cost little.
            bool usable = Settings.DlssUsable(store, card);
            int series = card.Series;
            bool generate = false;
            if (usable)
            {
                // (7.5, not 8: DXGI reports an 8 GB card as a little under 8 when the registry has no figure)
                // A middle-class card on a Series X profile (RTX 3070, 4060 Ti 16 GB) gets the lighter scene.
                bool lighter = (card.Gb > 0 && card.Gb < 7.5) || (card.Class == 1 && res == "1440");
                picks.Add(new KeyValuePair<string, string>("dlss", res == "4k" ? "performance" : lighter ? "balanced" : "quality"));
                picks.Add(new KeyValuePair<string, string>("fsr", "off"));
                // Frame Generation: RTX 40 and later, with memory to spare and GPU scheduling on. The Series S
                // profile leaves room for it from 6 GB (README: a 6 GB VRAM limit, Series S, DLSS Quality, FG on,
                // textures and faces intact, median 27.9 fps);
                // the Series X profiles want 10.
                if (series >= 40)
                {
                    int scheduling = GpuScheduling();
                    double fgNeed = res == "1080" ? 5.5 : 9.5;
                    if (card.Gb < fgNeed) notes.Add(res == "1080"
                        ? "A geração de quadros fica desligada abaixo de 6 GB de VRAM: ela precisa de memória própria."
                        : "A geração de quadros fica desligada abaixo de 10 GB de VRAM nos perfis Series X: ela precisa de memória própria.");
                    else if (scheduling == 0) notes.Add("A geração de quadros fica desligada: ative \"Agendamento de GPU acelerado por hardware\" no Windows (Configurações, Sistema, Tela, Elementos gráficos, Configurações padrão), reinicie o Windows e use este botão de novo.");
                    else
                    {
                        generate = true;
                        if (hz > 1 && hz < 60) notes.Add(string.Format("O monitor funciona a {0} Hz: dos 60 quadros por segundo da geração de quadros, ele mostra {0}.", hz));
                    }
                }
                else if (series >= 20)
                    notes.Add("A geração de quadros do DLSS exige RTX 40 ou posterior: nas RTX 20 e 30 o FPS exibido é o renderizado, e o DLSS Super Resolution é o que reduz o custo da GPU.");
                picks.Add(new KeyValuePair<string, string>("framegen", generate ? "1" : "0"));
            }
            else if (card.Nvidia && series >= 20 && Settings.StreamlineDir(store).Length == 0)
                notes.Add("Para usar DLSS, configure o NVIDIA Streamline na aba Avançado. Sem ele, \"FSR do jogo\" (experimental) também reduz o custo da GPU.");
            else if (card.Gb > 0)
                notes.Add("Sem DLSS nesta placa ou API: \"FSR do jogo\" (experimental, aba Gráficos) reduz o custo da GPU se o FPS ficar abaixo de 30.");
            // 30 is the rate the layer holds; 40 and 60 are experimental (60 can stall).
            picks.Add(new KeyValuePair<string, string>("fps", "title"));
            picks.Add(new KeyValuePair<string, string>("vram", "auto"));
            // (not "ondemand" under 11 GB any more: on 6-8 GB cards it left textures and faces missing)
            picks.Add(new KeyValuePair<string, string>("textures", "auto"));
            picks.Add(new KeyValuePair<string, string>("raytracing", "off"));
            picks.Add(new KeyValuePair<string, string>("ambient", "0.8"));
            picks.Add(new KeyValuePair<string, string>("reflections", "1"));
            if (generate) notes.Add("30 FPS com geração de quadros: 60 quadros por segundo são exibidos.");
            if (card.Laptop) notes.Add("GPU de notebook: ligue o notebook na tomada e use o modo de energia de desempenho; ela rende menos que a versão de mesa.");
            if (ram > 0 && ram < 30) notes.Add(string.Format("{0:0} GB de RAM: o PC testado tem 32 GB, e o jogo usa cerca de 48 GB de memória no total. O arquivo de paginação precisa cobrir o resto (Jogar avisa quando não consegue).", ram));
            if (threads < 12) notes.Add(string.Format("{0} threads de processador (testado: 16): o processador é o limite em cenas movimentadas, espere menos de 30 FPS nelas.", threads));
            return picks;
        }

        // Shows what was found and what would change, and sets it if the user agrees. Whether anything was set.
        // `quiet`: nothing is shown when the settings are the recommended ones already (the first start's look).
        public static bool Ask(IWin32Window owner, Store store, Card card, bool quiet)
        {
            string found;
            List<string> notes = new List<string>();
            List<KeyValuePair<string, string>> picks = For(store, card, out found, notes);
            Opt[] options = Settings.Options(card);
            StringBuilder text = new StringBuilder();
            text.Append("Detectado neste PC\n").Append(found).Append("\n\nAjustes recomendados\n");
            int changes = 0;
            foreach (KeyValuePair<string, string> pick in picks)
            {
                Opt o = Array.Find(options, delegate(Opt x) { return x.Key == pick.Key; });
                if (o == null) continue;
                int to = Array.IndexOf(o.Values, pick.Value), from = Array.IndexOf(o.Values, store.Get(o.Key, o.Otherwise));
                if (to < 0) continue;
                text.Append(o.Label).Append(": ").Append(o.Names[to]);
                if (from != to) { changes++; text.Append("   (atual: ").Append(from < 0 ? "?" : o.Names[from]).Append(")"); }
                text.Append("\n");
            }
            if (notes.Count > 0)
            {
                text.Append("\nObservações\n");
                foreach (string note in notes) text.Append("- ").Append(note).Append("\n");
            }
            text.Append("\nAs sugestões são estimativas baseadas no hardware detectado.");
            if (changes == 0)
            {
                if (quiet) return false;
                MessageBox.Show(owner, text + "\n\nEssas opções já estão aplicadas.", "Ajustes recomendados", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (MessageBox.Show(owner, text + "\n\nAplicar os ajustes sugeridos?",
                    "Ajustes recomendados", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return false;
            foreach (KeyValuePair<string, string> pick in picks) store.Set(pick.Key, pick.Value);
            store.Save();
            return true;
        }
    }

    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(24, 26, 31);
        public static readonly Color Panel = Color.FromArgb(34, 37, 44);
        public static readonly Color Text = Color.FromArgb(232, 234, 238);
        public static readonly Color Dim = Color.FromArgb(160, 166, 178);
        public static readonly Color Accent = Color.FromArgb(232, 142, 48);
        public static readonly Color Good = Color.FromArgb(120, 200, 130);
        public static readonly Font Body = new Font("Segoe UI", 9.5f);
        public static readonly Font Small = new Font("Segoe UI", 8.5f);
        public static readonly Font Head = new Font("Segoe UI Semibold", 17f);

        public static Button Button(string text, bool accent)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = accent ? Accent : Color.FromArgb(70, 75, 88);
            b.BackColor = accent ? Accent : Panel;
            b.ForeColor = accent ? Color.Black : Text;
            b.Font = accent ? new Font("Segoe UI Semibold", 10.5f) : Body;
            b.Height = 34;
            return b;
        }

        public static Label Label(string text, Font font, Color color)
        {
            Label l = new Label();
            l.Text = text; l.Font = font; l.ForeColor = color; l.BackColor = Color.Transparent; l.AutoSize = true;
            return l;
        }
    }

    // The rows of options: a label, a list, and (in the F1 menu) when a change takes effect.
    class OptionsPanel : Panel
    {
        readonly Store store;
        readonly Card card;
        readonly Opt[] options;
        readonly Dictionary<string, ComboBox> boxes = new Dictionary<string, ComboBox>();
        readonly Dictionary<string, string> atStart = new Dictionary<string, string>();
        bool filling;
        public Label Hint;
        public event Action<Opt> Changed;

        public OptionsPanel(Store store, Card card, bool menu, int width, bool advanced = false)
        {
            this.store = store; this.card = card;
            options = Array.FindAll(Settings.Options(card), o => menu || Settings.IsGraphics(o) != advanced);
            BackColor = Theme.Back;
            Width = width;
            int y = 0, labelWidth = 156, tagWidth = menu ? 96 : 0;
            foreach (Opt o in options)
            {
                Label l = Theme.Label(o.Label, Theme.Body, Theme.Text);
                l.Location = new Point(0, y + 5);
                Controls.Add(l);
                ComboBox c = new ComboBox();
                c.DropDownStyle = ComboBoxStyle.DropDownList;
                c.FlatStyle = FlatStyle.Flat;
                c.BackColor = Theme.Panel; c.ForeColor = Theme.Text; c.Font = Theme.Body;
                c.Location = new Point(labelWidth, y);
                c.Width = width - labelWidth - tagWidth - (menu ? 10 : 0);
                c.Items.AddRange(o.Names);
                c.Tag = o;
                c.AccessibleName = o.Label;
                c.SelectedIndexChanged += OnPick;
                c.Enter += delegate(object sender, EventArgs e) { ShowHint((Opt)((ComboBox)sender).Tag); };
                Controls.Add(c);
                boxes[o.Key] = c;
                if (menu)
                {
                    Label tag = Theme.Label(o.Live ? "imediato" : "ao reiniciar", Theme.Small, o.Live ? Theme.Good : Theme.Accent);
                    tag.Location = new Point(width - tagWidth, y + 6);
                    Controls.Add(tag);
                }
                y += 32;
            }
            Hint = new Label();
            Hint.Font = Theme.Small; Hint.ForeColor = Theme.Dim; Hint.BackColor = Theme.Back;
            Hint.Location = new Point(0, y + 4);
            Hint.Size = new Size(width, 48);
            Controls.Add(Hint);
            Height = y + 56;
            Fill();
            foreach (Opt o in options) atStart[o.Key] = store.Get(o.Key, o.Otherwise);
        }

        // Selections from the store; lists that cannot apply are greyed.
        public void Fill()
        {
            filling = true;
            foreach (Opt o in options)
            {
                ComboBox c = boxes[o.Key];
                int at = Array.IndexOf(o.Values, store.Get(o.Key, o.Otherwise));
                c.SelectedIndex = at < 0 ? Array.IndexOf(o.Values, o.Otherwise) : at;
            }
            bool dlss = Settings.DlssUsable(store, card);
            ComboBox option;
            if (boxes.TryGetValue("dlss", out option)) option.Enabled = dlss;
            if (boxes.TryGetValue("framegen", out option))
                option.Enabled = dlss && card.DlssFrameGen && store.Get("dlss", "off") != "off";
            if (boxes.TryGetValue("fsr", out option))
                option.Enabled = Settings.LowOutput(store) == null && !(dlss && store.Get("dlss", "off") != "off");
            if (boxes.TryGetValue("build", out option)) option.Enabled = Settings.DiagThere();
            filling = false;
        }

        // The options changed since this panel was made that need a restart.
        public int WaitingForRestart()
        {
            int n = 0;
            foreach (Opt o in options)
                if (!o.Live && atStart[o.Key] != store.Get(o.Key, o.Otherwise)) n++;
            return n;
        }

        void ShowHint(Opt o)
        {
            string more = "";
            if ((o.Key == "dlss" || o.Key == "framegen") && !Settings.DlssUsable(store, card))
                more = Settings.Backend(store) == "vulkan" ? " Disponível com DirectX 12."
                    : !card.Nvidia && card.Gb > 0 ? " GPU NVIDIA não detectada." : " Escolha a pasta Streamline na aba Avançado.";
            else if (o.Key == "framegen" && !card.DlssFrameGen && card.Series > 0)
                more = " Esta placa não tem: a geração de quadros do DLSS existe a partir da RTX 40.";
            Hint.Text = o.Hint + more;
        }

        void OnPick(object sender, EventArgs e)
        {
            if (filling) return;
            ComboBox c = (ComboBox)sender;
            Opt o = (Opt)c.Tag;
            if (c.SelectedIndex < 0) return;
            store.Set(o.Key, o.Values[c.SelectedIndex]);
            store.Save();
            Fill();
            ShowHint(o);
            if (Changed != null) Changed(o);
        }
    }

    class LoadingForm : Form
    {
        readonly Label stage, detail;
        readonly ProgressBar bar;
        readonly Button skip;
        public event Action Cancelled, Skipped;

        public LoadingForm()
        {
            Text = "IVlime-1.0";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back;
            AutoScaleDimensions = new SizeF(96f, 96f); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 236);
            Label head = Theme.Label("Preparando o jogo", Theme.Head, Theme.Text);
            head.Location = new Point(24, 18);
            stage = Theme.Label("", Theme.Body, Theme.Text);
            stage.Location = new Point(26, 66);
            bar = new ProgressBar();
            bar.Location = new Point(26, 94); bar.Size = new Size(508, 14);
            bar.Style = ProgressBarStyle.Marquee; bar.MarqueeAnimationSpeed = 25;
            detail = new Label();
            detail.Font = Theme.Small; detail.ForeColor = Theme.Dim;
            detail.Location = new Point(26, 114); detail.Size = new Size(508, 66);
            Button cancel = Theme.Button("Cancelar", false);
            cancel.Location = new Point(444, 186); cancel.Width = 90;
            cancel.Click += delegate { if (Cancelled != null) Cancelled(); };
            skip = Theme.Button("Compilar durante o jogo", false);
            skip.Location = new Point(236, 186); skip.Width = 198;
            skip.Visible = false;
            skip.Click += delegate { skip.Enabled = false; if (Skipped != null) Skipped(); };
            Controls.AddRange(new Control[] { head, stage, bar, detail, skip, cancel });
        }

        // done < 0 or total <= 0: no known end (the bar runs to and fro).
        // The pipelines can be left to the run (it compiles what is missing while playing).
        public void CanSkip(bool can) { skip.Visible = can; skip.Enabled = can; }

        public void Show_(string stageText, string detailText, int done, int total)
        {
            stage.Text = stageText;
            detail.Text = detailText;
            if (total > 0 && done >= 0)
            {
                bar.Style = ProgressBarStyle.Continuous;
                bar.Maximum = total; bar.Value = Math.Min(done, total);
            }
            else bar.Style = ProgressBarStyle.Marquee;
        }
    }

    // The settings while playing (F1).
    // The keyboard and mouse controls: %LOCALAPPDATA%\foxhound\controls.txt. The game reads it
    // (VICTORY_CONTROLS_FILE) when it starts and again within half a second of every change.
    // Lines "<function> <key> <key>" (virtual keys in hex, 0 for none), "mouse 0|1",
    // "sensitivity <x>", "invert_y 0|1", "deadzone <x>". A gamepad works beside them.
    class ControlSet
    {
        public static readonly string FilePath = Path.Combine(Store.Dir, "controls.txt");
        public static readonly string[] Names = {
            "menu", "view", "a", "b", "x", "y", "up", "down", "left", "right", "lb", "rb",
            "ls", "rs", "lt", "rt", "move_up", "move_down", "move_left", "move_right",
            "look_up", "look_down", "look_left", "look_right",
        };
        public static readonly string[] Labels = {
            "Menu (Start)", "View (Back)", "A", "B", "X", "Y", "D-pad up", "D-pad down", "D-pad left", "D-pad right",
            "Left bumper (LB)", "Right bumper (RB)", "Left stick click (LS)", "Right stick click (RS)",
            "Left trigger (LT)", "Right trigger (RT)", "Move forward", "Move back", "Move left", "Move right",
            "Look up", "Look down", "Look left", "Look right",
        };
        // The same as the game's own defaults (gameinput.rs, FUNCTIONS).
        static readonly int[] Defaults = {
            0x1B, 0, 0x09, 0, 0x0D, 0x20, 0x08, 0, 0x58, 0, 0x59, 0, 0x26, 0, 0x28, 0, 0x25, 0, 0x27, 0,
            0x51, 0, 0x45, 0, 0x46, 0x10, 0x48, 0x04, 0x5A, 0x02, 0x43, 0x01,
            0x57, 0, 0x53, 0, 0x41, 0, 0x44, 0, 0x49, 0, 0x4B, 0, 0x4A, 0, 0x4C, 0,
        };
        public readonly int[] Keys = new int[48];
        public bool Mouse = true;
        public double Sensitivity = 1.0;
        public bool InvertY;
        public double Deadzone = 0.2;

        public ControlSet() { Reset(); }

        public void Reset()
        {
            Array.Copy(Defaults, Keys, Keys.Length);
            Mouse = true; Sensitivity = 1.0; InvertY = false; Deadzone = 0.2;
        }

        public static ControlSet Load()
        {
            ControlSet c = new ControlSet();
            if (!File.Exists(FilePath)) return c;
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] w = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length < 2) continue;
                    double v;
                    if (w[0] == "mouse") c.Mouse = w[1] != "0";
                    else if (w[0] == "invert_y") c.InvertY = w[1] == "1";
                    else if (w[0] == "sensitivity" && double.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) c.Sensitivity = v;
                    else if (w[0] == "deadzone" && double.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) c.Deadzone = v;
                    else
                    {
                        int i = Array.IndexOf(Names, w[0]);
                        if (i < 0) continue;
                        for (int k = 0; k < 2; k++)
                        {
                            int key = 0;
                            if (k + 1 < w.Length) int.TryParse(w[k + 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out key);
                            c.Keys[2 * i + k] = key & 0xFF;
                        }
                    }
                }
            }
            catch (IOException) { }
            return c;
        }

        public void Save()
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < Names.Length; i++)
                b.AppendFormat(CultureInfo.InvariantCulture, "{0} {1:X2} {2:X2}\n", Names[i], Keys[2 * i], Keys[2 * i + 1]);
            b.AppendFormat(CultureInfo.InvariantCulture, "mouse {0}\nsensitivity {1:0.##}\ninvert_y {2}\ndeadzone {3:0.##}\n",
                Mouse ? 1 : 0, Sensitivity, InvertY ? 1 : 0, Deadzone);
            try { Directory.CreateDirectory(Store.Dir); File.WriteAllText(FilePath, b.ToString()); }
            catch (IOException) { }
        }

        public static string KeyName(int vk)
        {
            switch (vk)
            {
                case 0: return "-";
                case 0x01: return "Mouse left";
                case 0x02: return "Mouse right";
                case 0x04: return "Mouse middle";
                case 0x05: return "Mouse side 1";
                case 0x06: return "Mouse side 2";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0x14: return "Caps Lock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
            }
            if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            return ((Keys)vk).ToString();
        }
    }

    // Keys and mouse buttons for each pad function, and the mouse's camera settings. Each change
    // is saved at once (a running game takes it within half a second).
    class ControlsForm : Form
    {
        readonly ControlSet set = ControlSet.Load();
        readonly Button[] cells = new Button[48];
        readonly Label hint;
        readonly CheckBox mouse, invert;
        readonly NumericUpDown sensitivity;
        Button listening;
        bool justBound;
        bool filling;   // (setting the boxes saves nothing)

        public ControlsForm(bool overGame)
        {
            Text = "Foxhound controls";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false; TopMost = overGame; KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body;
            AutoScaleDimensions = new SizeF(96f, 96f); AutoScaleMode = AutoScaleMode.Dpi;
            Label head = Theme.Label("Controls: keyboard and mouse", Theme.Head, Theme.Text);
            head.Location = new Point(24, 16);
            hint = Theme.Label("Click a key, then press a key or a mouse button for it. Delete clears it. A gamepad works beside these.", Theme.Small, Theme.Dim);
            hint.Location = new Point(26, 54);
            Controls.AddRange(new Control[] { head, hint });
            for (int i = 0; i < 24; i++)
            {
                int col = i / 12, row = i % 12;
                int x = 24 + col * 440, y = 84 + row * 32;
                Label l = Theme.Label(ControlSet.Labels[i], Theme.Body, Theme.Text);
                l.Location = new Point(x, y + 6);
                Controls.Add(l);
                for (int k = 0; k < 2; k++)
                {
                    Button b = Theme.Button("", false);
                    b.Height = 28; b.Width = 118;
                    b.Location = new Point(x + 170 + k * 126, y);
                    b.Tag = 2 * i + k;
                    b.Click += delegate(object sender, EventArgs e) { Clicked((Button)sender); };
                    b.MouseDown += delegate(object sender, MouseEventArgs e) { Pressed((Button)sender, e); };
                    cells[2 * i + k] = b;
                    Controls.Add(b);
                }
            }
            int my = 84 + 12 * 32 + 14;
            mouse = new CheckBox(); mouse.Text = "The mouse turns the camera (the cursor is hidden over the game)";
            mouse.AutoSize = true; mouse.ForeColor = Theme.Text; mouse.Location = new Point(26, my);
            mouse.CheckedChanged += delegate { if (filling) return; set.Mouse = mouse.Checked; set.Save(); };
            Label sl = Theme.Label("Sensitivity", Theme.Body, Theme.Text);
            sl.Location = new Point(26, my + 34);
            sensitivity = new NumericUpDown();
            sensitivity.DecimalPlaces = 1; sensitivity.Increment = 0.1m; sensitivity.Minimum = 0.1m; sensitivity.Maximum = 5m;
            sensitivity.Width = 70; sensitivity.Location = new Point(110, my + 31);
            sensitivity.ValueChanged += delegate { if (filling) return; set.Sensitivity = (double)sensitivity.Value; set.Save(); };
            invert = new CheckBox(); invert.Text = "Invert vertical"; invert.AutoSize = true; invert.ForeColor = Theme.Text;
            invert.Location = new Point(210, my + 33);
            invert.CheckedChanged += delegate { if (filling) return; set.InvertY = invert.Checked; set.Save(); };
            Button defaults = Theme.Button("Defaults", false);
            defaults.Width = 120; defaults.Location = new Point(24 + 880 - 254, my + 26);
            defaults.Click += delegate { set.Reset(); set.Save(); Fill(); };
            Button done = Theme.Button("Done", true);
            done.Width = 120; done.Location = new Point(24 + 880 - 120, my + 26);
            done.Click += delegate { Close(); };
            Controls.AddRange(new Control[] { mouse, sl, sensitivity, invert, defaults, done });
            ClientSize = new Size(24 + 880 + 24, my + 26 + 34 + 20);
            Fill();
        }

        void Fill()
        {
            filling = true;
            for (int n = 0; n < 48; n++) cells[n].Text = ControlSet.KeyName(set.Keys[n]);
            mouse.Checked = set.Mouse;
            sensitivity.Value = Math.Max(sensitivity.Minimum, Math.Min(sensitivity.Maximum, (decimal)set.Sensitivity));
            invert.Checked = set.InvertY;
            filling = false;
        }

        void Clicked(Button b)
        {
            if (justBound) { justBound = false; return; }
            if (listening != null) listening.Text = ControlSet.KeyName(set.Keys[(int)listening.Tag]);
            listening = b;
            b.Text = "press a key...";
        }

        // While a key is being chosen, a mouse button pressed over it is the choice.
        void Pressed(Button b, MouseEventArgs e)
        {
            if (listening == null) return;
            int vk = e.Button == MouseButtons.Left ? 0x01 : e.Button == MouseButtons.Right ? 0x02 : e.Button == MouseButtons.Middle ? 0x04
                : e.Button == MouseButtons.XButton1 ? 0x05 : e.Button == MouseButtons.XButton2 ? 0x06 : 0;
            if (vk == 0) return;
            justBound = e.Button == MouseButtons.Left;
            Bind(vk);
        }

        void Bind(int vk)
        {
            int n = (int)listening.Tag;
            set.Keys[n] = vk;
            set.Save();
            listening.Text = ControlSet.KeyName(vk);
            listening = null;
            string also = "";
            for (int m = 0; m < 48; m++)
                if (vk != 0 && m != n && set.Keys[m] == vk) also += (also.Length > 0 ? ", " : "") + ControlSet.Labels[m / 2];
            hint.Text = also.Length > 0 ? ControlSet.KeyName(vk) + " is also: " + also + "." : "Saved.";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (listening != null)
            {
                Keys k = keyData & System.Windows.Forms.Keys.KeyCode;
                if (k == System.Windows.Forms.Keys.F1 || k == System.Windows.Forms.Keys.F2)
                {
                    hint.Text = "F1 and F2 belong to the launcher (settings, frame capture).";
                    return true;
                }
                Bind(k == System.Windows.Forms.Keys.Delete ? 0 : (int)k & 0xFF);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    class MenuForm : Form
    {
        readonly OptionsPanel panel;
        readonly Label waiting;
        public event Action Back, Restart, Quit;
        public event Action<Opt> Changed;

        public MenuForm(Store store, Card card)
        {
            Text = "IVlime-1.0 · Gráficos";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; TopMost = true; KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Back;
            AutoScaleDimensions = new SizeF(96f, 96f); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(680, 520);
            Padding = new Padding(1);
            Label head = Theme.Label("Configurações", Theme.Head, Theme.Text);
            head.Location = new Point(28, 20);
            Label note = Theme.Label("Pressione F1 ou Esc para voltar ao jogo.", Theme.Small, Theme.Dim);
            note.Location = new Point(30, 58);
            panel = new OptionsPanel(store, card, true, 624);
            panel.Location = new Point(28, 88);
            panel.Changed += delegate(Opt o) { Count(); if (Changed != null) Changed(o); };
            waiting = Theme.Label("", Theme.Small, Theme.Accent);
            waiting.Location = new Point(30, 88 + panel.Height + 2);
            Label other = Theme.Label("Pasta do jogo e runtimes: abra a aba Avançado do launcher.", Theme.Small, Theme.Dim);
            other.Location = new Point(30, 88 + panel.Height + 22);
            int by = 88 + panel.Height + 52;
            Button back = Theme.Button("Voltar ao jogo", true);
            back.Location = new Point(28, by); back.Width = 160;
            Button keys = Theme.Button("Controles", false);
            keys.Location = new Point(198, by); keys.Width = 130;
            keys.Click += delegate { using (ControlsForm f = new ControlsForm(true)) f.ShowDialog(this); };
            back.Click += delegate { if (Back != null) Back(); };
            Button restart = Theme.Button("Reiniciar o jogo", false);
            restart.Location = new Point(338, by); restart.Width = 150;
            restart.Click += delegate
            {
                if (Ask("Restart the game now?\n\nSettings marked \"after restart\" take effect. Progress since the title's last save is lost.") && Restart != null) Restart();
            };
            Button quit = Theme.Button("Fechar o jogo", false);
            quit.Location = new Point(498, by); quit.Width = 154;
            quit.Click += delegate
            {
                if (Ask("Quit the game?\n\nProgress since the title's last save is lost.") && Quit != null) Quit();
            };
            Controls.AddRange(new Control[] { head, note, panel, waiting, other, back, keys, restart, quit });
            ClientSize = new Size(680, by + 34 + 26);
            KeyDown += delegate(object sender, KeyEventArgs e) { if ((e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1) && Back != null) Back(); };
            Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Accent)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            };
            Count();
        }

        bool Ask(string text)
        {
            return MessageBox.Show(this, text, "IVlime-1.0", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void Count()
        {
            int n = panel.WaitingForRestart();
            waiting.Text = n == 0 ? "" : n == 1 ? "1 changed setting takes effect after a restart of the game." : n + " changed settings take effect after a restart of the game.";
        }

        public void Refill() { panel.Fill(); Count(); }
    }

    class MainForm : Form
    {
        readonly Store store = Store.Load();
        readonly Card card = Card.Detect();
        readonly string here = Path.GetDirectoryName(Application.ExecutablePath);
        readonly TextBox gameBox, streamlineBox, vulkanBox, cacheBox, extraBox;
        readonly Label status;
        readonly Button cacheButton;
        readonly ToolTip tips = new ToolTip();
        readonly OptionsPanel panel, advancedPanel;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();

        LoadingForm loading;
        MenuForm menu;
        Process game;          // the running title
        Process tool;          // a preparing tool
        volatile bool cancelled;
        volatile bool skippedWarm;
        long priorityCheckedAt;
        bool priorityErrorLogged;
        StreamWriter log;
        string logPath = "";
        IntPtr window = IntPtr.Zero;
        bool quitting;

        string Victory { get { return Path.Combine(here, Settings.Diag(store) ? "victory-diag.exe" : "victory.exe"); } }
        string runBinary;
        string runBackend;
        bool auditAtOnce;

        string VulkanDirectory { get { return store.Get("vulkan_dir", Path.Combine(here, "vulkan-runtime")); } }

        string PrepareBinary(string backend)
        {
            if (backend == "d3d12") return Victory;
            string source = VulkanDirectory;
            List<string> files = new List<string> { Path.Combine(source, "d3d12.dll"),
                Path.Combine(source, "d3d12core.dll"), Path.Combine(source, "dxgi.dll") };
            foreach (string file in files)
                if (!File.Exists(file)) throw new IOException("Vulkan dependency missing: " + file);
            string unwind = Path.Combine(source, "libunwind.dll");
            if (File.Exists(unwind)) files.Add(unwind);
            files.Add(Victory);

            StringBuilder version = new StringBuilder();
            using (System.Security.Cryptography.SHA256 digest = System.Security.Cryptography.SHA256.Create())
            {
                foreach (string file in files)
                    using (FileStream input = File.OpenRead(file))
                        version.Append(Convert.ToBase64String(digest.ComputeHash(input)));
                version.Insert(0, Path.GetFileName(Victory));
                string key = BitConverter.ToString(digest.ComputeHash(Encoding.UTF8.GetBytes(version.ToString()))).Replace("-", "");
                string runtime = Path.Combine(Store.Dir, "runtime", key.Substring(0, 24));
                Directory.CreateDirectory(runtime);
                foreach (string file in files)
                {
                    string destination = Path.Combine(runtime, Path.GetFileName(file));
                    if (File.Exists(destination)) continue;
                    string temporary = destination + ".new";
                    File.Copy(file, temporary, true);
                    File.Move(temporary, destination);
                }
                return Path.Combine(runtime, Path.GetFileName(Victory));
            }
        }

        void VulkanFailure(string message)
        {
            BackToLauncher(message);
            if (MessageBox.Show(this, message + "\n\nUse DirectX 12 for the next launch?", "Vulkan",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            store.Set("backend", "d3d12");
            store.Save();
            panel.Fill();
        }

        readonly bool playAtOnce;
        readonly bool prepareOnly;

        // Arguments: --game <folder or executable> sets the game folder; --play starts at once
        // with the saved settings (for a shortcut that skips this window); --prepare translates the
        // shaders and compiles the pipelines with the saved settings, then closes without starting
        // the game.
        public MainForm(string[] args)
        {
            for (int n = 0; n < args.Length; n++)
            {
                if (args[n] == "--backend")
                {
                    if (++n == args.Length || (args[n] != "d3d12" && args[n] != "vulkan"))
                        throw new ArgumentException("Use --backend d3d12 or --backend vulkan.");
                    store.Set("backend", args[n]);
                    store.Save();
                }
                else if (args[n] == "--vulkan-dir" && n + 1 < args.Length)
                {
                    store.Set("vulkan_dir", Path.GetFullPath(args[++n]));
                    store.Save();
                }
                else if (args[n] == "--audit") auditAtOnce = true;
                else if (args[n] == "--play") playAtOnce = true;
                else if (args[n] == "--prepare") { playAtOnce = true; prepareOnly = true; }
                else if (args[n] == "--game" && n + 1 < args.Length)
                {
                    string given = args[++n];
                    string exe = File.Exists(given) ? given : Directory.Exists(given) ? Settings.FindExecutable(given) : null;
                    if (exe != null) { store.Set("game_exe", Path.GetFullPath(exe)); store.Save(); }
                }
            }
            Text = "IVlime-1.0";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back;
            AutoScaleDimensions = new SizeF(96f, 96f); AutoScaleMode = AutoScaleMode.Dpi;
            const int x = 24, w = 620;
            Label head = Theme.Label("IVlime", Theme.Head, Theme.Text);
            head.Location = new Point(x, 16);
            Label version = Theme.Label("1.0", Theme.Small, Theme.Accent);
            version.Location = new Point(x + 76, 24);
            Label hardware = Theme.Label(card.Gb > 0 ? card.Name + " · " + card.Gb.ToString("0.#") + " GB de VRAM" : "GPU não identificada", Theme.Small, Theme.Dim);
            hardware.Location = new Point(x, 54);
            gameBox = PathRow(this, "Pasta do jogo", x, 84, w, PickGame);
            if (card.Gb > 0 && (card.Gb < 11 || card.Class == 0))
            {
                // Under 11 GB, or an entry-class card with more (RTX 3060 12 GB): the Series S profile.
                if (!store.Has("resolution")) store.Set("resolution", "1080");
                // Textures stay "auto": on demand left the opening's textures and models missing on 6-8 GB cards.
                // Installs whose first start set "ondemand" by this rule are moved back once.
                if (!store.Has("textures_auto_v2") && store.Get("textures", "auto") == "ondemand") store.Set("textures", "auto");
            }
            if (!store.Has("textures_auto_v2")) { store.Set("textures_auto_v2", "1"); store.Save(); }
            TabControl tabs = new TabControl();
            // Quick presets: one click sets the graphics lists together.
            Label presetLabel = Theme.Label("Predefinição", Theme.Body, Theme.Text);
            presetLabel.Location = new Point(x, 129);
            string[][] presets = card.Desktop4060 ? new[] {
                new[] { "performance", "1080p Perf.", "Series S, DirectX 12, DLSS Desempenho e geração 2×." },
                new[] { "balanced", "1080p Eq.", "Series S, DirectX 12, DLSS Equilibrado e geração 2×." },
                new[] { "quality", "1440p Exp.", "Series X, DirectX 12, DLSS Equilibrado e geração 2×. Perfil experimental." },
            } : new[] {
                new[] { "performance", "Desempenho", "Menor custo: 1080p, upscaling em Desempenho, luz constante, sem reflexos estimados." },
                new[] { "balanced", "Equilibrado", "O recomendado para esta placa, com a luz estimada." },
                new[] { "quality", "Qualidade", "Imagem mais nítida: perfil Series X quando a placa permite, DLAA ou DLSS Qualidade." },
            };
            for (int n = 0; n < presets.Length; n++)
            {
                string which = presets[n][0], title = presets[n][1];
                Button b = Theme.Button(title, false);
                b.Location = new Point(x + 156 + n * 124, 122); b.Size = new Size(116, 30);
                tips.SetToolTip(b, presets[n][2]);
                b.Click += delegate { ApplyPreset(which, title); };
                Controls.Add(b);
            }
            Controls.Add(presetLabel);
            tabs.Location = new Point(x, 164);
            tabs.Size = new Size(w, 440);
            tabs.Font = Theme.Body;
            TabPage graphics = new TabPage("Gráficos") { BackColor = Theme.Back, AutoScroll = true };
            TabPage advanced = new TabPage("Avançado") { BackColor = Theme.Back, AutoScroll = true };
            tabs.TabPages.AddRange(new[] { graphics, advanced });
            const int tabX = 12, tabWidth = w - 44;
            panel = new OptionsPanel(store, card, false, tabWidth);
            panel.Location = new Point(tabX, 12);
            panel.Hint.Text = "Selecione uma opção para ver como ela afeta o jogo.";
            graphics.Controls.Add(panel);

            streamlineBox = PathRow(advanced, "NVIDIA Streamline", tabX, 12, tabWidth, PickStreamline);
            vulkanBox = PathRow(advanced, "Runtime Vulkan", tabX, 44, tabWidth, PickVulkan);
            cacheBox = PathRow(advanced, "Pasta do cache", tabX, 76, tabWidth, PickCache);
            advancedPanel = new OptionsPanel(store, card, false, tabWidth, true);
            advancedPanel.Location = new Point(tabX, 116);
            // Below the advanced lists, however many there are.
            int extraY = advancedPanel.Location.Y + advancedPanel.Height + 8;
            Label extraLabel = Theme.Label("Opções do runtime", Theme.Body, Theme.Text);
            extraLabel.Location = new Point(tabX, extraY + 4);
            extraBox = new TextBox();
            extraBox.Multiline = true; extraBox.ScrollBars = ScrollBars.Vertical;
            extraBox.BackColor = Theme.Panel; extraBox.ForeColor = Theme.Text; extraBox.BorderStyle = BorderStyle.FixedSingle;
            extraBox.Font = new Font("Consolas", 9f);
            extraBox.Location = new Point(tabX + 156, extraY); extraBox.Size = new Size(tabWidth - 156, 48);
            extraBox.AccessibleName = "Opções do runtime";
            extraBox.Text = store.Get("extra", "").Replace("\n", "\r\n");
            extraBox.Enter += delegate { advancedPanel.Hint.Text = "Use uma opção NOME=valor por linha. Essas opções têm prioridade sobre as listas."; };
            extraBox.Leave += delegate { store.Set("extra", extraBox.Text.Replace("\r", "")); store.Save(); };
            Button check = Theme.Button("Verificar sistema", false);
            check.Location = new Point(tabX, extraY + 60); check.Size = new Size(150, 30);
            check.Click += delegate { SystemCheck(); };
            cacheButton = Theme.Button("Limpar cache", false);
            cacheButton.Location = new Point(tabX + 160, extraY + 60); cacheButton.Size = new Size(190, 30);
            cacheButton.Click += delegate { ClearCache(); };
            advanced.Controls.AddRange(new Control[] { advancedPanel, extraLabel, extraBox, check, cacheButton });

            status = new Label();
            status.Font = Theme.Small; status.ForeColor = Theme.Accent;
            status.Location = new Point(x, 612); status.Size = new Size(w, 28);
            Button play = Theme.Button("Jogar", true);
            play.Location = new Point(x, 644); play.Size = new Size(184, 40);
            Button keys = Theme.Button("Controles", false);
            keys.Location = new Point(x + 196, 647); keys.Width = 100;
            keys.Click += delegate { using (ControlsForm f = new ControlsForm(false)) f.ShowDialog(this); };
            play.Click += delegate { Play(); };
            Button shortcut = Theme.Button("Criar atalho", false);
            shortcut.Location = new Point(x + 304, 647); shortcut.Width = 110;
            shortcut.Click += delegate { status.Text = MakeShortcut() ? "Atalho do IVlime criado na área de trabalho." : "Não foi possível criar o atalho."; };
            Button logs = Theme.Button("Logs", false);
            logs.Location = new Point(x + 422, 647); logs.Width = 72;
            logs.Click += delegate { Directory.CreateDirectory(Store.LogDir); Process.Start("explorer.exe", "\"" + Store.LogDir + "\""); };
            Button quit = Theme.Button("Fechar", false);
            quit.Location = new Point(x + w - 90, 647); quit.Width = 90;
            quit.Click += delegate { Close(); };
            Button recommend = Theme.Button("Ajustes recomendados", false);
            recommend.Location = new Point(x + w - 184, 20); recommend.Size = new Size(184, 34);
            recommend.Click += delegate
            {
                if (Recommended.Ask(this, store, card, false)) { panel.Fill(); advancedPanel.Fill(); status.Text = "Ajustes recomendados aplicados."; }
            };
            Controls.AddRange(new Control[] { head, version, hardware, recommend, tabs, status, play, keys, shortcut, logs, quit });
            ClientSize = new Size(w + 2 * x, 708);
            AcceptButton = play;
            ActiveControl = play;
            watch.Interval = 40;
            watch.Tick += delegate { Watch(); };
            Shown += delegate { FirstStart(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                store.Set("extra", extraBox.Text.Replace("\r", ""));
                store.Save();
                if (game != null && !quitting) { e.Cancel = true; Hide(); }
            };
            // A Streamline folder beside the launcher or in VICTORY_STREAMLINE_DIR is taken when none is set.
            if (Settings.StreamlineDir(store).Length == 0) { FindStreamline(); store.Save(); }
            ShowPaths();
            panel.Fill();
        }

        TextBox PathRow(Control parent, string label, int x, int y, int w, Action pick)
        {
            Label l = Theme.Label(label, Theme.Body, Theme.Text);
            l.Location = new Point(x, y + 5);
            TextBox t = new TextBox();
            t.ReadOnly = true; t.BackColor = Theme.Panel; t.ForeColor = Theme.Text; t.BorderStyle = BorderStyle.FixedSingle;
            t.Font = Theme.Body;
            t.Location = new Point(x + 156, y + 1); t.Width = w - 156 - 96;
            t.AccessibleName = label;
            Button b = Theme.Button("Escolher…", false);
            b.Location = new Point(x + w - 88, y - 1); b.Size = new Size(88, 28);
            b.AccessibleName = "Escolher " + label;
            b.Click += delegate { pick(); };
            parent.Controls.AddRange(new Control[] { l, t, b });
            return t;
        }

        void ShowPaths()
        {
            string exe = store.Get("game_exe", "");
            gameBox.Text = exe.Length > 0 ? Path.GetDirectoryName(exe) : "Pasta não selecionada";
            string sl = Settings.StreamlineDir(store);
            streamlineBox.Text = sl.Length > 0 ? sl : "Não configurado · DLSS indisponível";
            vulkanBox.Text = VulkanDirectory;
            string cache = Settings.CacheDir(store);
            cacheBox.Text = cache.Length > 0 ? cache : "(padrão: " + Settings.DefaultCacheDir + ")";
        }

        void FirstStart()
        {
            if (!File.Exists(Victory))
            {
                status.Text = "Coloque victory.exe na mesma pasta que IVlime-1.0.exe.";
                return;
            }
            if (playAtOnce)
            {
                Play();
                return;
            }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe)) status.Text = "Escolha a pasta do jogo para começar.";
        }

        void PickGame()
        {
            while (true)
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "Selecione a pasta que contém o executável do jogo.";
                    d.ShowNewFolderButton = false;
                    string now = store.Get("game_exe", "");
                    if (now.Length > 0) d.SelectedPath = Path.GetDirectoryName(now);
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    string exe = Settings.FindExecutable(d.SelectedPath);
                    if (exe != null)
                    {
                        store.Set("game_exe", exe);
                        store.Save();
                        ShowPaths();
                        status.Text = "";
                        return;
                    }
                    if (MessageBox.Show(this, "The title's executable was not found in\n" + d.SelectedPath + "\nEscolher outra pasta?", "IVlime-1.0", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return;
                }
            }
        }

        // The folder of sl.interposer.dll: the folder given, or below it (an SDK's bin\x64).
        static string InterposerFolder(string folder, int depth)
        {
            try
            {
                if (File.Exists(Path.Combine(folder, "sl.interposer.dll"))) return folder;
                if (depth == 0) return null;
                foreach (string sub in Directory.GetDirectories(folder))
                {
                    string name = Path.GetFileName(sub).ToLowerInvariant();
                    if (name == "development" || name == "arm64" || name == "x86") continue;   // unsigned or other builds
                    string found = InterposerFolder(sub, depth - 1);
                    if (found != null) return found;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        void FindStreamline()
        {
            foreach (string guess in new string[] { Environment.GetEnvironmentVariable("VICTORY_STREAMLINE_DIR"), Path.Combine(here, "streamline") })
            {
                if (string.IsNullOrEmpty(guess) || !Directory.Exists(guess)) continue;
                string found = InterposerFolder(guess, 3);
                if (found != null)
                {
                    store.Set("streamline_dir", found);
                    // As when the folder is chosen by hand, unless a DLSS mode was chosen already.
                    if (!store.Has("dlss")) store.Set("dlss", "quality");
                    return;
                }
            }
            if (!store.Has("dlss")) store.Set("dlss", "off");
        }

        // A quick preset: the graphics lists set together for this card (what DLSS or FSR, the console
        // profile and the light's stand-in cost), then shown. The API, display, VRAM limit and the
        // advanced lists stay as they are.
        void ApplyPreset(string which, string title)
        {
            if (card.Desktop4060)
            {
                store.Set("backend", "d3d12");
                store.Set("resolution", which == "quality" ? "1440" : "1080");
                store.Set("dlss", which == "performance" ? "performance" : "balanced");
                store.Set("framegen", "1");
                store.Set("priority", "high");
                store.Set("fsr", "off");
                store.Set("fps", "title");
                store.Set("textures", "auto");
                store.Set("raytracing", "off");
                store.Save();
                panel.Fill();
                advancedPanel.Fill();
                string issue = FrameGenIssue();
                status.Text = issue ?? ("Predefinição " + title + " aplicada.");
                return;
            }
            bool dlss = Settings.DlssUsable(store, card);
            bool roomy = card.Gb >= 11 && card.Class != 0;
            bool generate = dlss && card.DlssFrameGen && card.Gb >= 5.5 && Recommended.GpuScheduling() != 0;
            store.Set("raytracing", "off");
            store.Set("textures", "auto");
            store.Set("fps", "title");
            if (which == "performance")
            {
                store.Set("resolution", "1080");
                store.Set("dlss", dlss ? "performance" : "off");
                store.Set("fsr", dlss ? "off" : "performance");
                store.Set("framegen", generate ? "1" : "0");
                store.Set("ambient", "constant:0.5");
                store.Set("reflections", "0");
                store.Set("pipewait", "16");
                store.Set("texstage", "8");
            }
            else if (which == "quality")
            {
                store.Set("resolution", roomy ? "1440" : "1080");
                store.Set("dlss", dlss ? (roomy ? "dlaa" : "quality") : "off");
                store.Set("fsr", "off");
                store.Set("framegen", "0");
                store.Set("ambient", "0.8");
                store.Set("reflections", "1");
                store.Set("pipewait", "500");
                store.Set("texstage", "32");
            }
            else
            {
                store.Set("resolution", roomy ? "1440" : "1080");
                store.Set("dlss", dlss ? (card.Class == 1 && roomy ? "balanced" : "quality") : "off");
                store.Set("fsr", dlss ? "off" : "quality");
                store.Set("framegen", generate ? "1" : "0");
                store.Set("ambient", "0.8");
                store.Set("reflections", "1");
                store.Set("pipewait", "100");
                store.Set("texstage", "16");
            }
            store.Save();
            panel.Fill();
            advancedPanel.Fill();
            status.Text = "Predefinição \"" + title + "\" aplicada. Ajuste qualquer opção abaixo se quiser.";
        }

        string FrameGenIssue()
        {
            if (store.Get("framegen", "0") == "0") return null;
            if (Settings.Backend(store) != "d3d12") return "A geração de quadros DLSS requer DirectX 12.";
            if (store.Get("dlss", "off") == "off") return "Ative DLSS para usar a geração de quadros.";
            if (card.Gb > 0 && !card.DlssFrameGen) return "A geração de quadros DLSS requer GeForce RTX 40 ou posterior.";
            string folder = Settings.StreamlineDir(store);
            string[] required = { "sl.dlss.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll", "nvngx_dlss.dll", "nvngx_dlssg.dll" };
            if (folder.Length == 0 || Array.Exists(required, name => !File.Exists(Path.Combine(folder, name))))
                return "Configure o Streamline completo na aba Avançado para ativar DLSS e geração de quadros.";
            if (Recommended.GpuScheduling() == 0) return "Ative o agendamento de GPU acelerado por hardware e reinicie o Windows.";
            return null;
        }

        // What this PC has that the game needs, each line marked OK or with what to do.
        void SystemCheck()
        {
            StringBuilder t = new StringBuilder();
            Action<bool, string> line = delegate(bool good, string text) { t.Append(good ? "✔  " : "✖  ").Append(text).Append("\n"); };
            line(card.Gb >= 6, card.Gb > 0
                ? string.Format("Placa de vídeo: {0}, {1:0.#} GB{2}", card.Name, card.Gb, card.Gb < 6 ? " (menos de 6 GB: espere texturas lentas)" : "")
                : "Placa de vídeo não identificada.");
            bool avx2 = false;
            try { avx2 = Native.IsProcessorFeaturePresent(40); } catch (Exception) { }
            line(avx2, avx2 ? "Processador com AVX2." : "O processador não tem AVX2: a versão publicada do runtime não roda nele.");
            line(Environment.ProcessorCount >= 12, string.Format("{0} threads de processador{1}.", Environment.ProcessorCount,
                Environment.ProcessorCount >= 12 ? "" : " (testado com 16: cenas movimentadas ficam abaixo de 30 FPS)"));
            string memory = MemoryCheck.Warning();
            line(memory == null, memory == null
                ? string.Format("Memória: {0:0} GB de RAM e arquivo de paginação suficientes.", Math.Ceiling(MemoryCheck.RamGb()))
                : "Memória virtual curta: deixe o arquivo de paginação gerenciado pelo sistema (o jogo usa até cerca de 48 GB).");
            int scheduling = Recommended.GpuScheduling();
            line(scheduling != 0, scheduling == 1 ? "Agendamento de GPU acelerado por hardware ligado."
                : scheduling == 0 ? "Agendamento de GPU acelerado por hardware desligado: a geração de quadros precisa dele."
                : "Agendamento de GPU acelerado por hardware: não foi possível ler.");
            string exe = store.Get("game_exe", "");
            line(exe.Length > 0 && File.Exists(exe), exe.Length > 0 && File.Exists(exe) ? "Pasta do jogo: " + Path.GetDirectoryName(exe) : "Pasta do jogo não escolhida.");
            string fgIssue = FrameGenIssue();
            if (fgIssue != null) line(false, fgIssue);
            if (card.Nvidia)
                line(Settings.StreamlineDir(store).Length > 0, Settings.StreamlineDir(store).Length > 0
                    ? "NVIDIA Streamline encontrado: DLSS disponível no DirectX 12."
                    : "NVIDIA Streamline não configurado: sem DLSS (aba Avançado).");
            if (Settings.Backend(store) == "vulkan")
            {
                string[] dlls = { "d3d12.dll", "d3d12core.dll", "dxgi.dll" };
                bool all = Array.TrueForAll(dlls, delegate(string d) { return File.Exists(Path.Combine(VulkanDirectory, d)); });
                line(all, all ? "Runtime Vulkan encontrado." : "Runtime Vulkan incompleto em " + VulkanDirectory + ".");
            }
            try
            {
                string root = Path.GetPathRoot(CacheBase());
                double free = new DriveInfo(root).AvailableFreeSpace / 1073741824.0;
                line(free >= 20, string.Format("Espaço livre na unidade do cache ({0}): {1:0} GB{2}", root, free, free >= 20 ? "" : " (deixe ao menos 20 GB)"));
            }
            catch (Exception) { }
            MessageBox.Show(this, t.ToString(), "Verificar sistema", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // The folder whose backend folders ("d3d12", "vulkan") hold the caches.
        string CacheBase()
        {
            string chosen = Settings.CacheDir(store);
            return chosen.Length > 0 ? chosen : Settings.DefaultCacheDir;
        }

        // Deletes the translated shaders and compiled pipelines of both APIs (only the layer's own
        // backend folders, never the folder chosen for them), after asking; they are made again.
        void ClearCache()
        {
            if (game != null)
            {
                status.Text = "Feche o jogo antes de limpar o cache.";
                return;
            }
            string[] folders = { Path.Combine(CacheBase(), "d3d12"), Path.Combine(CacheBase(), "vulkan") };
            long bytes = 0;
            Cursor = Cursors.WaitCursor;
            foreach (string f in folders)
            {
                if (!Directory.Exists(f)) continue;
                try
                {
                    foreach (string file in Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
                    {
                        try { bytes += new FileInfo(file).Length; } catch (IOException) { }
                    }
                }
                catch (Exception) { }
            }
            Cursor = Cursors.Default;
            if (bytes == 0)
            {
                status.Text = "O cache já está vazio.";
                return;
            }
            string question = string.Format(
                "Apagar {0:0.0} GB de shaders traduzidos e pipelines compilados em {1}?\n\n" +
                "Eles são feitos de novo na próxima partida: a tradução leva de 2 a 5 minutos, e as primeiras cenas travam até os pipelines voltarem.",
                bytes / 1073741824.0, CacheBase());
            if (MessageBox.Show(this, question, "Limpar cache", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            int failed = 0;
            foreach (string f in folders)
            {
                if (!Directory.Exists(f)) continue;
                try { Directory.Delete(f, true); } catch (Exception) { failed++; }
            }
            status.Text = failed == 0 ? "Cache apagado. Ele é refeito na próxima partida." : "Parte do cache não pôde ser apagada (algum arquivo em uso).";
        }

        // The folder of the translated shaders and pipelines (several GB): another drive when C: is full.
        void PickCache()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "A folder for Foxhound's caches (translated shaders, pipelines: several GB). They are made again there on the next start (once). The old folder (" + Settings.DefaultCacheDir + " unless changed before) can then be deleted by hand. Choose the default folder to go back.";
                d.ShowNewFolderButton = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string chosen = Path.GetFullPath(d.SelectedPath);
                bool isDefault = string.Equals(chosen.TrimEnd(Path.DirectorySeparatorChar), Settings.DefaultCacheDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
                store.Set("cache_dir", isDefault ? "" : chosen);
                store.Save();
                ShowPaths();
            }
        }

        void PickVulkan()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Selecione a pasta que contém d3d12.dll, d3d12core.dll e dxgi.dll.";
                d.ShowNewFolderButton = false;
                if (Directory.Exists(VulkanDirectory)) d.SelectedPath = VulkanDirectory;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (string dll in new[] { "d3d12.dll", "d3d12core.dll", "dxgi.dll" })
                {
                    if (File.Exists(Path.Combine(d.SelectedPath, dll))) continue;
                    MessageBox.Show(this, "Arquivo ausente: " + dll, "Runtime Vulkan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                store.Set("vulkan_dir", d.SelectedPath);
                store.Save();
                ShowPaths();
            }
        }

        void PickStreamline()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "The folder of NVIDIA's Streamline SDK (the one you downloaded from NVIDIA and unpacked; its bin\\x64 holds sl.interposer.dll).";
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string found = InterposerFolder(d.SelectedPath, 3);
                if (found == null)
                {
                    MessageBox.Show(this, "O arquivo sl.interposer.dll não foi encontrado nessa pasta.", "IVlime-1.0", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                store.Set("streamline_dir", found);
                if (store.Get("dlss", "off") == "off") store.Set("dlss", "quality");
                store.Save();
                ShowPaths();
                panel.Fill();
            }
        }

        bool MakeShortcut()
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "IVlime-1.0.lnk");
                IShellLinkW link = (IShellLinkW)new ShellLinkObject();
                link.SetPath(Application.ExecutablePath);
                link.SetWorkingDirectory(here);
                link.SetDescription("IVlime-1.0");
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(path, false);
                return true;
            }
            catch (Exception) { return false; }
        }

        // ---- preparing and starting ----

        void Play()
        {
            if (game != null || loading != null) return;
            store.Set("extra", extraBox.Text.Replace("\r", ""));
            store.Save();
            if (!File.Exists(Victory)) { status.Text = "Coloque victory.exe na mesma pasta que IVlime-1.0.exe."; return; }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe)) { PickGame(); exe = store.Get("game_exe", ""); if (exe.Length == 0 || !File.Exists(exe)) return; }
            string memory = MemoryCheck.Warning();
            if (memory != null && MessageBox.Show(this, memory, "IVlime-1.0", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Dictionary<string, string> env = Settings.Environment_(store, card);
            runBackend = Settings.Backend(store);
            if (auditAtOnce)
            {
                env["VICTORY_PIPELINE_AUDIT"] = "1";
                env["VICTORY_LOG"] = "info";
            }
            env["VICTORY_GAME_DIR"] = Path.GetDirectoryName(exe);
            string fgIssue = FrameGenIssue();
            if (fgIssue != null) status.Text = fgIssue;
            string console = Settings.SeriesS(store) ? "series-s" : "series-x";
            cancelled = false;
            skippedWarm = false;
            loading = new LoadingForm();
            loading.Skipped += delegate { skippedWarm = true; EndProcess(tool); };
            loading.Cancelled += delegate { cancelled = true; EndProcess(tool); EndProcess(game); };
            loading.Show();
            Hide();
            Thread t = new Thread(delegate() { Prepare(exe, console, env); });
            t.IsBackground = true;
            t.Start();
        }

        void Ui(Action a)
        {
            try { if (IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        void Stage(string stage, string detail, int done, int total)
        {
            Ui(delegate { if (loading != null) loading.Show_(stage, detail, done, total); });
        }

        // (Worker thread.) Shaders, pipelines, then the title.
        void Prepare(string exe, string console, Dictionary<string, string> env)
        {
            try
            {
                Directory.CreateDirectory(Store.LogDir);
                Directory.CreateDirectory(env["VICTORY_CACHE_DIR"]);
                if (runBackend == "vulkan")
                {
                    env["VKD3D_SHADER_CACHE_PATH"] = Native.DriverPath(env["VICTORY_CACHE_DIR"]);
                    env["DXVK_LOG_PATH"] = Native.DriverPath(Store.LogDir);
                }
                runBinary = PrepareBinary(runBackend);
                Dictionary<string, string> toolEnv = new Dictionary<string, string>(env, StringComparer.OrdinalIgnoreCase);
                FileInfo layer = new FileInfo(runBinary);
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in toolEnv)
                    if (Array.IndexOf(Settings.NotOfShaders, p.Key.ToUpperInvariant()) < 0) parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                string stamp = layer.Length + " " + layer.LastWriteTimeUtc.Ticks + " " + layer.DirectoryName + " " + Path.GetDirectoryName(exe) + " " + string.Join(" ", parts.ToArray());
                string stampFile = Path.Combine(env["VICTORY_CACHE_DIR"], "prepared.txt");
                string before = File.Exists(stampFile) ? File.ReadAllText(stampFile) : "";
                string prepLog = Path.Combine(Store.LogDir, "prepare-" + runBackend + ".log");
                File.WriteAllText(prepLog, "");
                Stage("Verificando API gráfica", FrameGenIssue() ?? runBackend, -1, 0);
                int checkedBackend = RunTool("backend-check " + runBackend, toolEnv, prepLog, delegate { });
                if (cancelled) { Ui(delegate { BackToLauncher("Operação cancelada."); }); return; }
                if (checkedBackend != 0) throw new IOException("Graphics device check failed. See " + prepLog);
                int jobs = MemoryCheck.CompileJobs(Environment.ProcessorCount);
                DateTime began = DateTime.Now;
                if (before != stamp)
                {
                    int total = 0;
                    int.TryParse(store.Get("shader_total", "0"), out total);
                    // The title 1.0.2.1 has 25,758 (before a first pass has counted them here).
                    if (total == 0) total = 25758;
                    int last = 0;
                    Stage("Translating the title's shaders", "Once per version of Foxhound and set of switches: a few minutes.", -1, 0);
                    int code = RunTool("shaders \"" + Path.GetDirectoryName(exe).TrimEnd('\\') + "\" --jobs " + jobs, toolEnv, prepLog, delegate(string line)
                    {
                        Match m = Regex.Match(line, @"^(\d+) shaders in the cache");
                        if (!m.Success) return;
                        last = int.Parse(m.Groups[1].Value);
                        Stage("Translating the title's shaders", string.Format("{0:N0} shaders done, {1:0} s. Once per version of Foxhound and set of switches.", last, (DateTime.Now - began).TotalSeconds), last, total);
                    });
                    if (cancelled) { Ui(delegate { BackToLauncher("Operação cancelada."); }); return; }
                    if (code != 0) { Ui(delegate { BackToLauncher("The shaders could not be prepared. See " + prepLog); }); return; }
                    File.WriteAllText(stampFile, stamp);
                    if (last > 0) { int t = last; Ui(delegate { store.Set("shader_total", t.ToString()); store.Save(); }); }
                }
                began = DateTime.Now;
                Stage("Compilando pipelines", "Those earlier runs asked for. Seconds; much longer after an update of Foxhound or of the graphics driver.", -1, 0);
                int known = -1;
                Ui(delegate { if (loading != null) loading.CanSkip(true); });
                int warmed = RunTool("warm --jobs " + Math.Max(1, jobs * 2 / 3), toolEnv, prepLog, delegate(string line)
                {
                    Match k = Regex.Match(line, @"^(\d+) pipelines known");
                    if (k.Success) known = int.Parse(k.Groups[1].Value);
                    Match m = Regex.Match(line, @"^(\d+) of (\d+), ");
                    if (!m.Success) return;
                    int done = int.Parse(m.Groups[1].Value), all = int.Parse(m.Groups[2].Value);
                    double spent = (DateTime.Now - began).TotalSeconds;
                    double left = done > 0 ? spent * (all - done) / done : 0;
                    string rest = left >= 90 ? string.Format("about {0:0} minutes left", left / 60) : string.Format("about {0:0} s left", left);
                    string slow = left >= 600 ? " The graphics driver is compiling them anew (after an update, or the first time from this folder). Skip starts the game now; they are then compiled as scenes need them, with a slow picture at first." : "";
                    Stage("Compilando pipelines", string.Format("{0:N0} of {1:N0}, {2}.", done, all, rest) + slow, done, all);
                });
                Ui(delegate { if (loading != null) loading.CanSkip(false); });
                if (cancelled) { Ui(delegate { BackToLauncher("Operação cancelada."); }); return; }
                if (warmed != 0 && !skippedWarm)
                {
                    Ui(delegate { BackToLauncher("A preparação de pipelines falhou. Consulte " + prepLog); });
                    return;
                }
                if (prepareOnly)
                {
                    Ui(delegate { if (loading != null) { loading.Close(); loading = null; } Application.Exit(); });
                    return;
                }
                Stage("Iniciando o jogo", known == 0
                    ? "First run on this PC: every scene compiles its pipelines the first time it is shown. The first scene keeps the loading picture while they are made (up to two minutes); later ones can be slow and miss objects for about a minute. This is remembered; the next start compiles them here, ahead. F1 while playing: settings."
                    : "The window appears in about half a minute. F1 while playing: settings, restart, quit.", -1, 0);
                Ui(delegate { Start(exe, console, env); });
            }
            catch (Exception e)
            {
                string text = e.Message;
                Ui(delegate
                {
                    if (runBackend == "vulkan") VulkanFailure(text);
                    else BackToLauncher("Could not prepare: " + text);
                });
            }
        }

        static ProcessStartInfo Info(string exe, string arguments, string folder, Dictionary<string, string> env)
        {
            ProcessStartInfo i = new ProcessStartInfo(exe, arguments);
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardOutput = true; i.RedirectStandardError = true;
            i.StandardOutputEncoding = Encoding.UTF8; i.StandardErrorEncoding = Encoding.UTF8;
            i.WorkingDirectory = folder;
            // Switches left over in this session do not reach the run.
            List<string> old = new List<string>();
            foreach (System.Collections.DictionaryEntry e in i.EnvironmentVariables)
                if (e.Key.ToString().StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)) old.Add(e.Key.ToString());
            foreach (string k in old) i.EnvironmentVariables.Remove(k);
            foreach (KeyValuePair<string, string> p in env) i.EnvironmentVariables[p.Key] = p.Value;
            return i;
        }

        int RunTool(string arguments, Dictionary<string, string> env, string logFile, Action<string> line)
        {
            object gate = new object();
            using (StreamWriter w = new StreamWriter(logFile, true, new UTF8Encoding(false)))
            using (Process p = new Process())
            {
                w.AutoFlush = true;
                p.StartInfo = Info(runBinary, arguments, Path.GetDirectoryName(runBinary), env);
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (gate) { w.WriteLine(e.Data); }
                    line(e.Data);
                };
                p.OutputDataReceived += on;
                p.ErrorDataReceived += on;
                lock (gate) { w.WriteLine("> victory.exe " + arguments); }
                p.Start();
                tool = p;
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                p.WaitForExit();
                tool = null;
                return p.ExitCode;
            }
        }

        // Ends a tool or the game. The processes `victory warm` starts end by themselves at their
        // next line once the one that started them is gone.
        static void EndProcess(Process p)
        {
            if (p == null) return;
            try
            {
                if (p.HasExited) return;
                p.Kill();
                p.WaitForExit(5000);
            }
            catch (Exception) { }
        }

        void Start(string exe, string console, Dictionary<string, string> env)
        {
            if (cancelled) { BackToLauncher("Operação cancelada."); return; }
            try
            {
                // The last 8 logs are kept.
                string[] old = Directory.GetFiles(Store.LogDir, "foxhound-*.log");
                Array.Sort(old, StringComparer.Ordinal);
                for (int n = 0; n < old.Length - 7; n++) { try { File.Delete(old[n]); } catch (IOException) { } }
                // A capture trigger left by an earlier run (the layer watches the file and does not remove it) would
                // capture this run's first frame, and a run takes one capture: F2 then did nothing (2026-11-29).
                try { File.Delete(Path.Combine(Settings.CaptureDir, "go")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                logPath = Path.Combine(Store.LogDir, "foxhound-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + runBackend + ".log");
                log = new StreamWriter(logPath, false, new UTF8Encoding(false));
                log.AutoFlush = true;
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, string> p in env) if (p.Key != "VICTORY_GAME_DIR") parts.Add(p.Key + "=" + p.Value);
                parts.Sort(StringComparer.Ordinal);
                log.WriteLine("# launcher " + Application.ProductVersion + "; card: " + card.Name + string.Format(" {0:0.#} GB", card.Gb) + "; backend=" + runBackend + "; console=" + console + "; display=" + store.Get("display", "fullscreen") + "; switches: " + string.Join(" ", parts.ToArray()));
                Process p2 = new Process();
                p2.StartInfo = Info(runBinary, "run \"" + exe + "\" --console " + console + " --execute", Path.GetDirectoryName(runBinary), env);
                StreamWriter w = log;
                DataReceivedEventHandler on = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    if (e.Data.StartsWith("victory-key ", StringComparison.Ordinal))
                    {
                        string key = e.Data.Substring(12).Trim();
                        Ui(delegate { GameKey(key); });
                    }
                    lock (w) { try { w.WriteLine(e.Data); } catch (ObjectDisposedException) { } }
                };
                p2.OutputDataReceived += on;
                p2.ErrorDataReceived += on;
                p2.Start();
                p2.BeginOutputReadLine(); p2.BeginErrorReadLine();
                game = p2;
                priorityCheckedAt = 0;
                priorityErrorLogged = false;
                SetPriority();
                window = IntPtr.Zero;
                watch.Start();
            }
            catch (Exception e)
            {
                BackToLauncher("The title could not be started: " + e.Message);
            }
        }

        void BackToLauncher(string text)
        {
            watch.Stop();
            if (loading != null) { loading.Close(); loading = null; }
            if (menu != null) { menu.Close(); menu = null; }
            if (game != null) { try { game.Dispose(); } catch (Exception) { } game = null; }
            if (log != null) { lock (log) { log.Dispose(); } log = null; }
            window = IntPtr.Zero;
            status.Text = text;
            panel.Fill();
            Show();
            Activate();
        }

        // The last "Error: ..." line the game wrote, with a space in front; "" if none.
        string LastError()
        {
            try
            {
                // The game's output is read to its end first.
                if (game != null) game.WaitForExit();
                string found = "";
                using (FileStream f = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(f))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                        if (line.StartsWith("Error: ", StringComparison.Ordinal)) found = line.Substring(7);
                }
                return found.Length > 0 ? "\n\n" + found + "\n\n" : "";
            }
            catch (Exception) { return ""; }
        }

        // ---- while the title runs (every 40 ms) ----

        void Watch()
        {
            if (game == null) return;
            if (game.HasExited)
            {
                int code = 0;
                try { code = game.ExitCode; } catch (InvalidOperationException) { }
                if (quitting) { Application.Exit(); return; }
                if (code != 0 && runBackend == "vulkan")
                {
                    VulkanFailure("Vulkan exited with code " + code + "." + LastError() + " See " + logPath);
                    return;
                }
                BackToLauncher(window == IntPtr.Zero
                    ? "The title ended before its window appeared (code " + code + ")." + LastError() + " The rest is at the end of the newest log (Logs)."
                    : "The title ended (code " + code + "). Log: " + Path.GetFileName(logPath));
                return;
            }
            if (store.Get("priority", "auto") == "high")
            {
                long now = Stopwatch.GetTimestamp();
                if (now - priorityCheckedAt >= Stopwatch.Frequency)
                {
                    priorityCheckedAt = now;
                    SetPriority();
                }
            }
            if (window == IntPtr.Zero)
            {
                game.Refresh();
                IntPtr h = game.MainWindowHandle;
                if (h == IntPtr.Zero) return;
                window = h;
                // Again now that the runtime's own startup setting is behind it.
                SetPriority();
                if (loading != null) { loading.Close(); loading = null; }
            }
        }

        // A key the game's window was given (its line "victory-key F1" on standard output).
        void GameKey(string key)
        {
            if (game == null) return;
            if (key == "F1")
            {
                if (menu != null && menu.Visible) CloseMenu();
                else OpenMenu();
            }
            // F2 (diagnostics build): the frame being drawn is saved.
            else if (key == "F2" && Settings.Diag(store))
            {
                try
                {
                    Directory.CreateDirectory(Settings.CaptureDir);
                    File.WriteAllText(Path.Combine(Settings.CaptureDir, "go"), "go");
                    File.AppendAllText(Path.Combine(Settings.CaptureDir, "notes.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " F2, log " + Path.GetFileName(logPath) + "\r\n");
                }
                catch (IOException) { }
            }
        }

        void SetPriority()
        {
            if (game == null) return;
            try
            {
                // "auto": what the runtime sets itself (above normal), the tested setting.
                string p = store.Get("priority", "auto");
                ProcessPriorityClass expected = p == "high" ? ProcessPriorityClass.High
                    : p == "above" || p == "auto" ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;
                game.Refresh();
                if (game.PriorityClass == expected) return;
                game.PriorityClass = expected;
                if (log != null) lock (log) { log.WriteLine("Prioridade do jogo: " + game.PriorityClass); }
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception e)
            {
                if (!priorityErrorLogged && log != null)
                {
                    priorityErrorLogged = true;
                    lock (log) { log.WriteLine("Não foi possível aplicar a prioridade: " + e.Message); }
                }
            }
        }

        void OpenMenu()
        {
            if (menu == null)
            {
                menu = new MenuForm(store, card);
                menu.Back += CloseMenu;
                menu.Changed += delegate(Opt o)
                {
                    if (o.Key == "priority") SetPriority();
                };
                menu.Restart += delegate { RestartGame(); };
                menu.Quit += delegate { quitting = true; EndGame(); };
            }
            menu.Refill();
            PlaceMenu();
            menu.Show();
            menu.Activate();
        }

        void PlaceMenu()
        {
            Rectangle m = window != IntPtr.Zero ? Screen.FromHandle(window).Bounds : Screen.PrimaryScreen.Bounds;
            menu.Location = new Point(m.Left + (m.Width - menu.Width) / 2, m.Top + (m.Height - menu.Height) / 2);
        }

        void CloseMenu()
        {
            if (menu != null) menu.Hide();
            if (window != IntPtr.Zero) Native.SetForegroundWindow(window);
        }

        // Asks the window to close, then ends the process (the title has no way out of its own).
        void EndGame()
        {
            if (menu != null) menu.Hide();
            Process p = game;
            if (p == null) return;
            try
            {
                if (!p.HasExited) { p.CloseMainWindow(); if (!p.WaitForExit(2500)) EndProcess(p); p.WaitForExit(5000); }
            }
            catch (Exception) { }
        }

        void RestartGame()
        {
            EndGame();
            BackToLauncher("");
            Play();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (Mutex one = new Mutex(true, "FoxHound-RTX4060-Launcher", out first))
            {
                if (!first)
                {
                    MessageBox.Show("O IVlime já está aberto. Pressione F1 no jogo para acessar as configurações.", "IVlime-1.0", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try { Application.Run(new MainForm(args)); }
                catch (ArgumentException error)
                {
                    MessageBox.Show(error.Message, "IVlime-1.0", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
