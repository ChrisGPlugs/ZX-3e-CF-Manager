# Folder workflow (version 1)

The CLI can export every live file in every supported +3DOS (type 03) partition to a new local folder, or create an empty folder template. Neither export command modifies the input image, uses physical-device access, or writes an image. The separate Phase 2 packer consumes the versioned folder format and creates a new HDF.

## Export and template commands (PowerShell, from extracted development artifact)

```powershell
.\CLI\Zx3e.Cli.exe unpack "C:\ZX-3e\Images\software8.hdf" "C:\ZX-3e\UnpackedSoftware8"
.\CLI\Zx3e.Cli.exe template "C:\ZX-3e\Images\Workbench2.3_4Gb_8Bits_Vacio.hdf" "C:\ZX-3e\MyCollection"
```

Output parent must already exist. Destination itself must be new; existing files or directories, device namespaces and symbolic-link/junction parents are refused. A same-parent staging directory is published only after success and an unchanged source hash; it is removed on ordinary errors. This is a safety feature, not a security guarantee against a concurrent malicious local process.

## Portable folder layout

Example (synthetic names):
```text
Unpacked/
  manifest.json
  001_SOFTWARE/
    USER00/
      EXAMPLE.BAS
      DATA.BIN
    USER01/
      DATA.BIN
  002_UTILS/
    USER00/
```

Slot prefix preserves partition identity even with duplicate names. User 00–15 directories preserve CP/M user areas. An empty USER00 exists for every supported partition, including empty ones. Template creates the same partition directories without copying files (no claim about existing contents). To prepare an import, use existing USER00 or create USER01 through USER15 as appropriate.

The unpacker preserves validated 128-byte +3DOS headers and exact declared total length. Headerless exports are record-rounded bytes, as their precise final byte length cannot be recovered. It preserves ordinary host-safe names and extensions; unsafe characters, reserved DOS names, percent markers and case collisions are escaped or uniquely suffixed. Use the manifest to identify original names. Files are not renamed inside the source image. Unknown partition types are listed as metadata-only, with an explicit warning; system/free/unused/bad ranges are metadata-only, not exported or reconstructed. Unsupported directory statuses and malformed headers fail the unpack rather than silently producing an incomplete collection.

## Manifest schema

JSON version 1 uses PascalCase keys from the C# record types. Paths are relative to the output root with forward slashes. It includes:
- Mode (unpacked/template), source full-image SHA-256, HDF mode/version/data offset, physical and logical geometry; warnings.
- All original partition slots, record bytes (hex), allocated logical/track span, type, disposition and corresponding folder where supported. This is **metadata**, not a copy of system/unknown/free sectors.
- Each exported file: relative path, original normalized 11-byte CP/M name (hex), CP/M user, display name, logical bytes, record-rounded length, extent count, header status, read-only/system/archive flags and SHA-256 of exported bytes.
- File count. No file content in manifest.

Treat hashes in the manifest as original export baseline, not a requirement that intentionally edited files cannot be imported. New files can be added to a template; later import must validate user area, 8.3 name compatibility and collisions (with original manifest mapping for escaped names), allocation space, directory capacity, header validity and partition metadata before building a **new** HDF. Manifest is untrusted and must not be allowed to reference absolute paths, traversal, links or device paths. The Phase 2 packer validates these fields and refuses unsupported content or unsafe paths.

## Emulator testing

Files are exported in their original +3DOS/headerless representation, not automatically converted to TAP/TZX/SNA. Whether an individual file can open directly depends on its data type and emulator. BASIC programs, code blocks and multi-file software can require their original disk loading workflow. A future optional TAP conversion can be evaluated for suitable +3DOS files, with raw exports preserved. Testing only an individual file without its companion files may not establish that a game/application works.

## Proposed unpack → repack regression (Phase 2)

1. Open the original HDF read-only; record full-image and per-file hashes and partition/user/file metadata.
2. Unpack to a fresh directory. Verify counts, normalized names, lengths, headers/flags, file SHA-256, tree structure, and unchanged source hash.
3. Repack the untouched structure into a brand-new HDF in the requested storage mode; never overwrite the original. Use manifest geometry for like-for-like builds; explicit mode conversion must adjust physical geometry safely.
4. Re-open the new image, compare partition identity/type/layout/capacity and all live file keys/content hashes/attributes to the original, verify directory and allocation integrity, and confirm the original full-image SHA-256 is unchanged.
5. If exact byte-for-byte equality is required, a separate versioned lossless preservation mechanism must retain original HDF header, allocation layout/directory ordering, unused/deleted sectors/slack, odd high bytes and trailing bytes. This normalized folder export does not contain that information. An ordinary filesystem repack may be logically equivalent but have a different whole-image SHA-256. Do not require equality from normal repack or claim lossless cloning.
6. Validate actual loading with emulator/hardware where applicable. Repeat using synthetic files and privately held reference images (no original software, ROM, image or extracted content in Git).

A meaningful repack test compares **logical filesystem equality independently of physical byte equality**. Both are useful when appropriate, and neither is a substitute for an actual emulator/hardware test.

## Phase 2 experimental pack commands

From the **new Phase 2** Windows artifact:

```powershell
.\CLI\Zx3e.Cli.exe pack "C:\ZX-3e\Unpacked\software8" "C:\ZX-3e\software8-repacked.hdf"
.\CLI\Zx3e.Cli.exe compare "C:\ZX-3e\Images\software8.hdf" "C:\ZX-3e\software8-repacked.hdf"
```

Use a new output filename, outside the input folder. Existing files, device paths and symlink/junction parents are refused. All folder content, name mappings, header lengths/checksums, extent geometry, block capacity and directory slots are checked before creation. A same-directory temporary file is published without overwrite only after full parser read-back verification; stages are removed on ordinary errors. Source folders and original images are never modified. Input files are rechecked before publication. This is not a security guarantee against malicious concurrent local processes.

- The default is strict: an unpacked folder must match the manifest's original content hashes and file metadata, including the CP/M recorded length (even when larger than a headered file's logical length). Allocation locations and unused bytes are regenerated.
- Templates accept new files. An unpacked folder can be changed with explicit `--allow-changes`; new compatible names are uppercase 8.3, mapped original names retain exact case/identity and flags, removed paths are treated as intentional deletions. A renamed file is a deletion plus addition and its original flags are not automatically retained. No recursive subfolders other than partition/USER00–USER15.
- Valid +3DOS headers are preserved exactly. Newly added/edited headerless files are zero-padded to a 128-byte CP/M record boundary, with the padded content verified and count reported. No automatic conversion to another Spectrum file format.
- Same geometry and source storage layout only. Outputs have a canonical 128-byte HDF v1.0 header with CHS hints. This includes full 16-bit, packed 8-bit and interleaved 8-bit layouts; interleaved high bytes are newly zero-filled. RAW export folders may be packed into HDF with that layout.
- The first packer refuses shared disks, unsupported/bad partition types, gaps or surplus complete sectors, malformed records/headers and images larger than 32 GiB. A 32 MiB per-file limit follows the supported 11-bit logical extent number. It does not recreate boot files or other OS partition content. System and free partition **records** are retained; bytes outside the table and live-file/directory data are newly zero-filled, except unused directory entries (E5).
- Compare requires same layout, geometry, all raw partition records and all live files' original normalized name, user, recorded length, extent count, logical length, validated header status, attributes and SHA-256. It reads both images and confirms their hashes unchanged. Full HDF byte equality is not required for a normalized pack. Actual emulator and physical ROM compatibility are separate checks.

```powershell
.\CLI\Zx3e.Cli.exe pack "C:\ZX-3e\Unpacked\MyCollection" "C:\ZX-3e\MyCollection.hdf" --allow-changes
```

Only experimental new-file image creation is in scope; no in-place editing or physical devices.
