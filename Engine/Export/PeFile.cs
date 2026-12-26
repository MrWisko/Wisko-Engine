using System.Buffers.Binary;
using System.Text;

namespace Wisko.Engine.Export;

/// <summary>
/// Reads the parts of a Windows executable or DLL (PE32+) an export checks: its machine, subsystem,
/// the DLLs it imports (also delay-loaded ones) and its resources. Read-only, from the file's bytes; throws
/// <see cref="InvalidDataException"/> for a file that is not a PE image.
/// </summary>
public sealed class PeFile
{
    public const ushort MachineX64 = 0x8664;
    public const ushort SubsystemGui = 2;
    public const ushort SubsystemConsole = 3;

    private readonly byte[] _data;
    private readonly int _optionalHeader;
    private readonly bool _pe32Plus;
    private readonly List<(uint VirtualAddress, uint VirtualSize, uint RawOffset, uint RawSize)> _sections = [];

    private PeFile(byte[] data)
    {
        _data = data;
        if (data.Length < 0x40 || data[0] != 'M' || data[1] != 'Z')
        {
            throw new InvalidDataException("not a Windows executable (no MZ header)");
        }

        var pe = ReadInt32(0x3C);
        if (pe < 0 || pe + 24 > data.Length || ReadUInt32(pe) != 0x00004550)
        {
            throw new InvalidDataException("not a Windows executable (no PE header)");
        }

        HeaderOffset = pe;
        Machine = ReadUInt16(pe + 4);
        var sectionCount = ReadUInt16(pe + 6);
        var optionalSize = ReadUInt16(pe + 20);
        _optionalHeader = pe + 24;
        _pe32Plus = ReadUInt16(_optionalHeader) == 0x20B;
        for (var i = 0; i < sectionCount; i++)
        {
            var s = _optionalHeader + optionalSize + 40 * i;
            _sections.Add((ReadUInt32(s + 12), ReadUInt32(s + 8), ReadUInt32(s + 20), ReadUInt32(s + 16)));
        }
    }

    public int HeaderOffset { get; }

    public ushort Machine { get; }

    /// <summary>File offset of IMAGE_OPTIONAL_HEADER.Subsystem.</summary>
    public int SubsystemOffset => _optionalHeader + 68;

    public ushort Subsystem => ReadUInt16(SubsystemOffset);

    /// <summary>A .NET assembly (it has a CLR header): its imports are the runtime's business, not Windows'.</summary>
    public bool IsManaged => DataDirectory(14).Rva != 0;

    public static PeFile Read(string path) => new(File.ReadAllBytes(path));

    public static PeFile Read(byte[] data) => new(data);

    /// <summary>The DLLs this image imports, normal and delay-loaded, as written (e.g. "KERNEL32.dll").</summary>
    public IReadOnlyList<string> ImportedDlls()
    {
        var names = new List<string>();
        // Import directory (data directory 1): IMAGE_IMPORT_DESCRIPTOR, 20 bytes each, Name at +12.
        var (importRva, _) = DataDirectory(1);
        if (importRva != 0 && Offset(importRva) is { } imports)
        {
            for (var at = imports; at + 20 <= _data.Length; at += 20)
            {
                var nameRva = ReadUInt32(at + 12);
                if (nameRva == 0 && ReadUInt32(at) == 0 && ReadUInt32(at + 16) == 0)
                {
                    break;
                }

                if (Offset(nameRva) is { } name)
                {
                    names.Add(ReadAscii(name));
                }
            }
        }

        // Delay-load directory (data directory 13): IMAGE_DELAYLOAD_DESCRIPTOR, 32 bytes each, DllNameRVA at +4.
        var (delayRva, _) = DataDirectory(13);
        if (delayRva != 0 && Offset(delayRva) is { } delays)
        {
            for (var at = delays; at + 32 <= _data.Length; at += 32)
            {
                var nameRva = ReadUInt32(at + 4);
                if (nameRva == 0)
                {
                    break;
                }

                if (Offset(nameRva) is { } name)
                {
                    names.Add(ReadAscii(name));
                }
            }
        }

        return names;
    }

    /// <summary>The resources as (type, name or id, language, size); types and ids are numbers, names are text.</summary>
    public IReadOnlyList<(string Type, string Name, int Language, int Size, byte[] Data)> Resources()
    {
        var list = new List<(string, string, int, int, byte[])>();
        var (rva, _) = DataDirectory(2);
        if (rva == 0 || Offset(rva) is not { } root)
        {
            return list;
        }

        foreach (var (type, typeDir) in Entries(root, root))
        {
            foreach (var (name, nameDir) in Entries(root, typeDir))
            {
                foreach (var (language, leaf) in Entries(root, nameDir, leaves: true))
                {
                    var dataRva = ReadUInt32(leaf);
                    var size = ReadInt32(leaf + 4);
                    var bytes = Offset(dataRva) is { } at && at + size <= _data.Length ? _data.AsSpan(at, size).ToArray() : [];
                    list.Add((type, name, int.Parse(language, System.Globalization.CultureInfo.InvariantCulture), size, bytes));
                }
            }
        }

        return list;
    }

    private IEnumerable<(string Key, int Offset)> Entries(int root, int directory, bool leaves = false)
    {
        var named = ReadUInt16(directory + 12);
        var ids = ReadUInt16(directory + 14);
        for (var i = 0; i < named + ids; i++)
        {
            var entry = directory + 16 + 8 * i;
            var nameField = ReadUInt32(entry);
            var child = ReadUInt32(entry + 4);
            string key;
            if ((nameField & 0x80000000) != 0)
            {
                var at = root + (int)(nameField & 0x7FFFFFFF);
                key = Encoding.Unicode.GetString(_data, at + 2, ReadUInt16(at) * 2);
            }
            else
            {
                key = nameField.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var target = root + (int)(child & 0x7FFFFFFF);
            if (leaves == ((child & 0x80000000) == 0))
            {
                yield return (key, target);
            }
        }
    }

    private (uint Rva, uint Size) DataDirectory(int index)
    {
        var directories = _optionalHeader + (_pe32Plus ? 112 : 96);
        var count = ReadInt32(_optionalHeader + (_pe32Plus ? 108 : 92));
        return index < count ? (ReadUInt32(directories + 8 * index), ReadUInt32(directories + 8 * index + 4)) : (0, 0);
    }

    private int? Offset(uint rva)
    {
        foreach (var (va, vsize, raw, rawSize) in _sections)
        {
            if (rva >= va && rva < va + global::System.Math.Max(vsize, rawSize))
            {
                var offset = (long)rva - va + raw;
                return offset < _data.Length ? (int)offset : null;
            }
        }

        return null;
    }

    private string ReadAscii(int at)
    {
        var end = at;
        while (end < _data.Length && _data[end] != 0)
        {
            end++;
        }

        return Encoding.ASCII.GetString(_data, at, end - at);
    }

    private ushort ReadUInt16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(at));

    private uint ReadUInt32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(at));

    private int ReadInt32(int at) => BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(at));

    /// <summary>
    /// Whether a DLL name is part of Windows itself (every supported Windows 10/11 has it), so an exported game may
    /// import it without shipping it. Anything else must be in the game's Runtime folder.
    /// </summary>
    public static bool IsWindowsSystemDll(string dll)
    {
        var name = dll.ToLowerInvariant();
        return name.StartsWith("api-ms-win-", StringComparison.Ordinal) || name.StartsWith("ext-ms-win-", StringComparison.Ordinal)
            || WindowsDlls.Contains(name);
    }

    /// <summary>Microsoft Visual C++ runtime DLLs: not part of Windows (a player may not have them).</summary>
    public static bool IsVisualCppRuntimeDll(string dll)
    {
        var name = dll.ToLowerInvariant();
        return name.StartsWith("vcruntime", StringComparison.Ordinal) || name.StartsWith("msvcp", StringComparison.Ordinal)
            || name.StartsWith("concrt", StringComparison.Ordinal) || name.StartsWith("vcomp", StringComparison.Ordinal)
            || name.StartsWith("mfc", StringComparison.Ordinal) || name.StartsWith("ucrtbased", StringComparison.Ordinal);
    }

    private static readonly HashSet<string> WindowsDlls = new(StringComparer.Ordinal)
    {
        "kernel32.dll", "user32.dll", "gdi32.dll", "shell32.dll", "advapi32.dll", "ole32.dll", "oleaut32.dll", "ws2_32.dll",
        "ntdll.dll", "bcrypt.dll", "crypt32.dll", "secur32.dll", "ncrypt.dll", "version.dll", "winmm.dll", "opengl32.dll",
        "dwmapi.dll", "shlwapi.dll", "comctl32.dll", "comdlg32.dll", "imm32.dll", "dbghelp.dll", "psapi.dll", "iphlpapi.dll",
        "userenv.dll", "uxtheme.dll", "setupapi.dll", "cfgmgr32.dll", "hid.dll", "xinput1_4.dll", "dinput8.dll", "dxgi.dll",
        "d3d11.dll", "d3d12.dll", "d3dcompiler_47.dll", "winhttp.dll", "wininet.dll", "mswsock.dll", "rpcrt4.dll",
        "ucrtbase.dll", "msvcrt.dll", "normaliz.dll", "dnsapi.dll", "netapi32.dll", "wtsapi32.dll", "powrprof.dll",
        "propsys.dll", "shcore.dll", "mpr.dll", "credui.dll", "wldap32.dll", "msi.dll", "wintrust.dll", "combase.dll",
        "kernelbase.dll", "ntdsapi.dll", "dsrole.dll", "cabinet.dll", "avrt.dll", "mmdevapi.dll", "ksuser.dll", "winusb.dll",
        "sspicli.dll", "msvcp_win.dll", "win32u.dll", "gdiplus.dll", "d3d9.dll", "dwrite.dll", "d2d1.dll", "xinput9_1_0.dll", "wevtapi.dll",
        "pdh.dll", "authz.dll"
    };
}
