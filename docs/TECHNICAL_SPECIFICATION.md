# Technical specification — draft 0.1

## Objective and scope

Develop a modern Windows 11 CF card manager for +3e ROMs on the ZX Spectrum +2A/+3, initially with a simple 8-bit IDE adapter, and also support 16-bit interfaces. Work with conventional full-sector HDF, packed half-sector HDF, interleaved full-sector images of simple interfaces, and headerless physical disk images. Later enable physical removable devices, image creation, partition editing and file transfer. Do not treat Charea DOS formatting tools as IDEDOS formatters.

The baseline is an independent C#/.NET 10 implementation. A WPF GUI is planned; this choice can be reviewed before GUI development. CLI and core should be runnable and tested on Windows and Linux. Avoid native platform dependencies in the core.

## Layering

- Storage: random-access read-only byte source, header discovery, physical/usable sector mapping, checked offsets and bounded reads. Report source length, data offset, sector count, mode and compatibility warnings.
- IDEDOS: validated geometry, table location, exact partition records, partition sizes and physical spans. Preserve unknown metadata in the representation. Provide bounded views; reject inconsistent or ambiguous formats instead of guessing.
- Plus3DOS: XDPB interpretation, directory scanning, CP/M user areas/8.3 names/attributes, grouping by file/extent, allocation validation, exact headered and record-rounded headerless file lengths, raw-file extraction and hashes.
- CLI: inspect, list partitions, list files, validate, and export to a distinct host path; later provide conversion and write commands. Report failures with nonzero exit code.
- GUI: accessible native Windows interface, partition/file browser, drag-and-drop and progress/error reporting. Keep device permission elevation separate from normal image operations.
- Device: future Windows-only service/backend; use explicit raw-device access and a safety gate.

## Phase 1 acceptance

- Detect the supported HDF versions and RAW modes by validated structures rather than extension alone; handle CHS geometry from the IDEDOS system record (not a fixed default).
- Distinguish 256 usable bytes in an 8-bit ATA sector from the logical 512-byte IDEDOS sector; compute logical size from the inclusive largest-sector field, not HDF stride.
- List system, free, data and unknown partitions; use type 0x03 for +3DOS enumeration. Show declared logical capacity separately from CHS span.
- Parse 2 KiB and 8 KiB block fixtures; support both one-byte and two-byte allocation pointers, EXM and multi-extent files; distinguish user areas and preserve attributes.
- Identify valid headered files by signature, checksum and length; preserve their complete header when extracting raw +3DOS files. For headerless files return the record-rounded length, not an unprovable exact EOF.
- Report corruption explicitly: overlaps, invalid directory boundaries, pointer bounds and duplicate allocations, invalid or conflicting extents, unsupported formats and truncation.
- Verify all five genuine reference images against the baseline, plus synthetic HDF 1.0, 1.1, raw/interleaved and corruption fixtures. Compare file hashes between matching 8/16-bit images, and verify originals unchanged. No image writes, new disk formatting or physical disk opening.
- Run tests in automated CI. Do not claim real-image or hardware success from synthetic tests alone.

## Phase 2 editing requirements (experimental new-HDF packer; broader edits not implemented)

Support import/export of +3DOS files and headerless files, duplicate-name handling by user area, rename/delete, free block and directory entry accounting, creation/deletion/formatting of +3DOS partitions and blank images, HDF/RAW conversion. Preserve unknown partition types and reserved bytes. Plan changes and validate space before modifying; fail atomically on ENOSPC, duplicate names or invalid input. For file edits work on a staged copy or other explicitly reviewed transactional model and validate post-write; do not replace original unless the operation succeeds. Retain original headers and meaningful metadata; handle exact 65,536-byte input without wrapping the stored 32-bit file length; distinguish 16-bit BASIC length field from the outer 32-bit length. Some +3e ROMs have practical partition-size limits; initially target 16 MiB nominal +3DOS partitions and verify ROM compatibility.

## Physical device safety gate (not implemented)

Never target an enumerated drive by list index alone. On Windows, show stable identity (device ID/path, capacity, USB/CF/removable properties and accessible serial if present), disk/partition layout and exact operation. Removable status alone is not sufficient. Reject the Windows system/boot disk, any disk hosting OS boot files, pagefile, mounted system volume or ambiguous identity; revalidate identity and size directly before each destructive operation. Require explicit target selection plus typed/otherwise deliberate confirmation, provide backup and verify its result, lock/dismount affected volumes only when appropriate and verified, refuse if access or locking fails, and flush/read back and verify writes. Do not auto-write on connection. A device unplug/replug or topology change invalidates prior confirmation. Never implement a fallback that bypasses exclusions. Test on sacrificial CF cards only with owner consent and verified known device identity. Direct device operations must remain disabled by default until separately reviewed.

## Open questions

- Confirm actual ROM variant, adapter wiring and on-hardware CF geometry and sector behaviour using a safely captured image.
- Confirm sector-zero vs head-one shared-disk details and supported +3DOS ROM limits on real hardware.
- Verify exact ATA identify/header variants and CP/M attributes against original documentation and additional devices; preserve unknown metadata.
- Investigate Workbench catalogue files separately; do not regenerate them by default or bundle existing third-party files.
