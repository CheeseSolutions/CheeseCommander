using System.Collections.Frozen;

namespace CheeseCommander.Core.Files;

/// <summary>Tells a file's kind by its extension.</summary>
public static class FileKinds
{
    private static readonly FrozenDictionary<string, FileKind> ByExtension = new (FileKind Kind, string Extensions)[]
    {
        (FileKind.Text, "txt md markdown rst log nfo srt sub vtt tex diz"),
        (FileKind.Document, "pdf doc docx docm dot dotx odt ott rtf ppt pptx pps ppsx odp epub mobi azw3 djvu ps xps pages key"),
        (FileKind.Table, "xls xlsx xlsm xlsb ods csv tsv numbers db sqlite sqlite3 mdb accdb parquet"),
        (FileKind.Code,
            "c h cc cpp cxx hpp hxx cs csx fs fsx vb java kt kts scala go rs swift m mm py pyw rb php pl pm lua r jl dart zig nim hs ml ex exs erl clj js mjs cjs jsx ts tsx vue svelte "
            + "html htm xhtml css scss sass less xml xsd xsl xslt axaml xaml json jsonc json5 yaml yml toml ini cfg conf env properties sql graphql proto asm s "
            + "sln slnx csproj fsproj vbproj props targets gradle cmake mk diff patch ipynb"),
        (FileKind.Image, "png jpg jpeg jpe jxl gif bmp webp avif heic heif tif tiff ico icns svg svgz psd xcf kra ai eps raw cr2 cr3 nef arw dng orf rw2 tga dds qoi"),
        (FileKind.Audio, "mp3 flac ogg oga opus wav m4a aac wma aiff aif ape alac mid midi m3u m3u8 pls cue"),
        (FileKind.Video, "mp4 mkv webm avi mov wmv m4v mpg mpeg flv ogv 3gp m2ts mts vob"),
        (FileKind.Archive, "zip 7z rar tar gz tgz bz2 tbz2 xz txz zst tzst lz lz4 lzma br cab arj lzh ace jar war cpio z"),
        (FileKind.DiscImage, "iso img dmg vhd vhdx vmdk qcow2 vdi bin mdf nrg wim"),
        (FileKind.Program, "exe msi msix appx com bat cmd ps1 psm1 sh bash zsh fish appimage deb rpm pkg apk run dll so dylib sys flatpak flatpakref desktop lnk"),
        (FileKind.Font, "ttf otf ttc otc woff woff2 fon pfb"),
    }
        .SelectMany(k => k.Extensions.Split(' ').Select(e => (e, k.Kind)))
        .ToFrozenDictionary(p => p.e, p => p.Kind, StringComparer.OrdinalIgnoreCase);

    public static FileKind Of(FileEntry file) => ByExtension.GetValueOrDefault(file.Extension);
}
