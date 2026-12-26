using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Wisko.Engine.Export;

/// <summary>What the game's executable says about itself (its file properties in Windows).</summary>
public sealed record GameExecutableInfo(
    string ProductName,
    string ExecutableName,
    string Version,
    string Publisher,
    string Description,
    string Copyright);

/// <summary>
/// Makes an exported game's executable from the unchanged .NET application host of the player runtime:
/// <list type="number">
/// <item>its app path is set to the player in the Runtime folder ("Runtime\Wisko.Player.dll"; the host then finds the
/// bundled .NET in that folder: an app path with a folder in it makes the folder the app's root);</item>
/// <item>it becomes a Windows GUI program (no console window);</item>
/// <item>it gets the game's icon, its version information (name, version, publisher, copyright) and a manifest that asks
/// for no administrator rights (asInvoker) and declares Windows 10/11.</item>
/// </list>
/// Nothing else in the host changes. The result is not code-signed (see WISKO-EXPORT-SECURITY-AND-LICENSING.md).
/// </summary>
public static class GameExecutableWriter
{
    /// <summary>The .NET application host's placeholder for its app path (SHA-256 of "foobar"), present exactly once.</summary>
    public const string AppPathPlaceholder = "c3ab8ff13720e8ad9047dd39466b3c8974e592c2fa383d4a3960714caef0c4f2";

    public const string PlayerAppPath = @"Runtime\Wisko.Player.dll";

    private const int MaxAppPathBytes = 1024;
    private const ushort LanguageNeutral = 0;
    private const ushort LanguageEnglishUs = 0x0409;
    private const int RtIcon = 3;
    private const int RtGroupIcon = 14;
    private const int RtVersion = 16;
    private const int RtManifest = 24;

    /// <summary>Writes the executable to <paramref name="output"/> (replacing a file there). Throws with the reason on failure.</summary>
    public static void Write(string appHost, string output, GameExecutableInfo info, IReadOnlyList<RgbaImage>? icons, string appPath = PlayerAppPath)
    {
        var bytes = File.ReadAllBytes(appHost);
        SetAppPath(bytes, appPath);
        var pe = PeFile.Read(bytes);
        if (pe.Machine != PeFile.MachineX64)
        {
            throw new InvalidDataException("the application host is not an x64 program");
        }

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(pe.SubsystemOffset), PeFile.SubsystemGui);
        File.WriteAllBytes(output, bytes);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("the game's icon and version are written with Windows' own resource functions");
        }

        UpdateResources(output, info, icons);
    }

    /// <summary>Replaces the placeholder (there must be exactly one) with <paramref name="appPath"/> in UTF-8, zero-padded.</summary>
    public static void SetAppPath(byte[] host, string appPath)
    {
        var placeholder = Encoding.ASCII.GetBytes(AppPathPlaceholder);
        var at = host.AsSpan().IndexOf(placeholder);
        if (at < 0 || host.AsSpan(at + 1).IndexOf(placeholder) >= 0)
        {
            throw new InvalidDataException("the application host does not hold exactly one app path placeholder");
        }

        var path = Encoding.UTF8.GetBytes(appPath);
        if (path.Length > MaxAppPathBytes || at + MaxAppPathBytes > host.Length)
        {
            throw new InvalidDataException("the app path is too long");
        }

        // The host's buffer is 1025 bytes: the placeholder, then zeros. The path and a terminating zero go in its place.
        host.AsSpan(at, placeholder.Length).Clear();
        path.CopyTo(host, at);
        host[at + path.Length] = 0;
    }

    /// <summary>The app path a game executable starts (null when it is not a bound .NET application host).</summary>
    public static string? ReadAppPath(byte[] executable, byte[] appHostTemplate)
    {
        var at = appHostTemplate.AsSpan().IndexOf(Encoding.ASCII.GetBytes(AppPathPlaceholder));
        if (at < 0 || at >= executable.Length)
        {
            return null;
        }

        var end = executable.AsSpan(at).IndexOf((byte)0);
        return end <= 0 ? null : Encoding.UTF8.GetString(executable, at, end);
    }

    private static void UpdateResources(string path, GameExecutableInfo info, IReadOnlyList<RgbaImage>? icons)
    {
        var resources = new List<(int Type, int Id, ushort Language, byte[] Data)>();
        if (icons is { Count: > 0 })
        {
            var group = new MemoryStream();
            var writer = new BinaryWriter(group);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)icons.Count);
            for (var i = 0; i < icons.Count; i++)
            {
                var entry = IconImages.IconEntry(icons[i]);
                resources.Add((RtIcon, i + 1, LanguageNeutral, entry));
                writer.Write((byte)(icons[i].Width >= 256 ? 0 : icons[i].Width));
                writer.Write((byte)(icons[i].Height >= 256 ? 0 : icons[i].Height));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(entry.Length);
                writer.Write((ushort)(i + 1));
            }

            writer.Flush();
            resources.Add((RtGroupIcon, 1, LanguageNeutral, group.ToArray()));
        }

        resources.Add((RtVersion, 1, LanguageEnglishUs, VersionResource(info)));
        resources.Add((RtManifest, 1, LanguageNeutral, Encoding.UTF8.GetBytes(Manifest)));

        // A new executable can be held for a moment by an antivirus scan: try again a few times.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Apply(path, resources);
                return;
            }
            catch (Win32Exception ex) when (attempt < 5 && ex.NativeErrorCode is 32 or 5)
            {
                Thread.Sleep(200 * attempt);
            }
        }
    }

    private static void Apply(string path, List<(int Type, int Id, ushort Language, byte[] Data)> resources)
    {
        var handle = BeginUpdateResourceW(path, true);
        if (handle == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "the executable's resources could not be opened");
        }

        var committed = false;
        try
        {
            foreach (var (type, id, language, data) in resources)
            {
                if (!UpdateResourceW(handle, type, id, language, data, (uint)data.Length))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"resource {type}/{id} could not be written");
                }
            }

            committed = true;
        }
        finally
        {
            if (!EndUpdateResourceW(handle, !committed) && committed)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "the executable's resources could not be saved");
            }
        }
    }

    /// <summary>The application manifest: no administrator rights, Windows 10/11, long paths.</summary>
    public const string Manifest =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
        + "<assembly xmlns=\"urn:schemas-microsoft-com:asm.v1\" manifestVersion=\"1.0\">\r\n"
        + "  <trustInfo xmlns=\"urn:schemas-microsoft-com:asm.v2\">\r\n"
        + "    <security>\r\n"
        + "      <requestedPrivileges xmlns=\"urn:schemas-microsoft-com:asm.v3\">\r\n"
        + "        <requestedExecutionLevel level=\"asInvoker\" uiAccess=\"false\"/>\r\n"
        + "      </requestedPrivileges>\r\n"
        + "    </security>\r\n"
        + "  </trustInfo>\r\n"
        + "  <compatibility xmlns=\"urn:schemas-microsoft-com:compatibility.v1\">\r\n"
        + "    <application>\r\n"
        + "      <supportedOS Id=\"{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}\"/>\r\n"
        + "    </application>\r\n"
        + "  </compatibility>\r\n"
        + "  <application xmlns=\"urn:schemas-microsoft-com:asm.v3\">\r\n"
        + "    <windowsSettings>\r\n"
        + "      <longPathAware xmlns=\"http://schemas.microsoft.com/SMI/2016/WindowsSettings\">true</longPathAware>\r\n"
        + "    </windowsSettings>\r\n"
        + "  </application>\r\n"
        + "</assembly>\r\n";

    /// <summary>A VS_VERSIONINFO block (U.S. English, Unicode) with the game's name, version, publisher and copyright.</summary>
    public static byte[] VersionResource(GameExecutableInfo info)
    {
        ExportSettings.TryParseVersion(info.Version, out var n, out _);
        var fileVersionMs = (uint)(n[0] << 16 | n[1]);
        var fileVersionLs = (uint)(n[2] << 16 | n[3]);
        var fixedInfo = new byte[52];
        var f = fixedInfo.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(f, 0xFEEF04BD);
        BinaryPrimitives.WriteUInt32LittleEndian(f[4..], 0x00010000);
        BinaryPrimitives.WriteUInt32LittleEndian(f[8..], fileVersionMs);
        BinaryPrimitives.WriteUInt32LittleEndian(f[12..], fileVersionLs);
        BinaryPrimitives.WriteUInt32LittleEndian(f[16..], fileVersionMs);
        BinaryPrimitives.WriteUInt32LittleEndian(f[20..], fileVersionLs);
        BinaryPrimitives.WriteUInt32LittleEndian(f[24..], 0x3F);
        BinaryPrimitives.WriteUInt32LittleEndian(f[28..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(f[32..], 0x00040004); // VOS_NT_WINDOWS32
        BinaryPrimitives.WriteUInt32LittleEndian(f[36..], 1); // VFT_APP

        var strings = new List<(string Key, string Value)>
        {
            ("CompanyName", info.Publisher),
            ("FileDescription", info.Description.Length > 0 ? info.Description : info.ProductName),
            ("FileVersion", info.Version),
            ("InternalName", info.ExecutableName),
            ("LegalCopyright", info.Copyright),
            ("OriginalFilename", info.ExecutableName + ".exe"),
            ("ProductName", info.ProductName),
            ("ProductVersion", info.Version)
        };

        var stringTable = Block("040904B0", null, 1, strings.Select(s => Block(s.Key, Text(s.Value), 1, [], textLength: s.Value.Length + 1)).ToList());
        var stringFileInfo = Block("StringFileInfo", null, 1, [stringTable]);
        var translation = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(translation, 0x0409);
        BinaryPrimitives.WriteUInt16LittleEndian(translation.AsSpan(2), 1200);
        var varFileInfo = Block("VarFileInfo", null, 1, [Block("Translation", translation, 0, [])]);
        return Block("VS_VERSION_INFO", fixedInfo, 0, [stringFileInfo, varFileInfo]);
    }

    private static byte[] Text(string value) => Encoding.Unicode.GetBytes(value + "\0");

    // One version-information block: length, value length, type, key (UTF-16 with its zero), padding to 4 bytes, the
    // value, padding, then the children (each starting on 4 bytes). The length covers all of it.
    private static byte[] Block(string key, byte[]? value, ushort type, IReadOnlyList<byte[]> children, int? textLength = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)(textLength ?? value?.Length ?? 0));
        writer.Write(type);
        writer.Write(Encoding.Unicode.GetBytes(key + "\0"));
        Pad(writer);
        if (value is not null)
        {
            writer.Write(value);
        }

        foreach (var child in children)
        {
            Pad(writer);
            writer.Write(child);
        }

        writer.Flush();
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)bytes.Length);
        return bytes;
    }

    private static void Pad(BinaryWriter writer)
    {
        while (writer.BaseStream.Position % 4 != 0)
        {
            writer.Write((byte)0);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr BeginUpdateResourceW(string fileName, [MarshalAs(UnmanagedType.Bool)] bool deleteExistingResources);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateResourceW(IntPtr update, nint type, nint name, ushort language, byte[] data, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndUpdateResourceW(IntPtr update, [MarshalAs(UnmanagedType.Bool)] bool discard);
}
