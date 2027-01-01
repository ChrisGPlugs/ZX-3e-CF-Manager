# +3DOS filesystem — working notes (draft 0.1)

The type 03 IDEDOS partition's extended disk parameter block (XDPB) begins at partition-record offset 0x20; the values describe the logical filesystem, not the ATA geometry. CP/M record units are 128 bytes. Do not assume physical sector size equals logical sector size.

## XDPB fields (offset within XDPB)

| Offset (decimal) | Size | Meaning |
|---:|---:|---|
| 0 | 2 | SPT: records per logical track |
| 2 | 1 | BSH: block shift |
| 3 | 1 | BLM: block mask |
| 4 | 1 | EXM: extent mask |
| 5 | 2 | DSM: largest allocation block index |
| 7 | 2 | DRM: largest directory entry index |
| 9 | 1 | AL0: directory allocation bits |
| 10 | 1 | AL1: directory allocation bits |
| 11 | 2 | CKS: checksum-vector field |
| 13 | 2 | OFF: reserved tracks |
| 15 | 1 | PSH: logical-sector shift |
| 16 | 1 | PHM: logical-sector mask |
| 17–26 | 10 | Logical geometry and flags; preserve unmodified |

Block size = 128 * 2^BSH = 128*(BLM+1); validate consistency. Directory entry count = DRM+1; allocation block count = DSM+1. Directory starts after OFF*SPT*128 useful bytes relative to the partition start; allocation blocks are relative to this area. Verify directory and allocation ranges against declared partition size. Respect AL0/AL1 directory allocation bitmap (high-order bit first); require it to cover the directory, and do not allocate those reserved blocks. Logical sector expected 512 for type 03 in these fixtures; verify other variants rather than guessing. 60 Workbench partitions use 8 KiB blocks, one 2 KiB; all 61 have 512 directory entries.

## Directory records

Each record is 32 bytes, byte positions:
- 0: user/status. 0–15 are live user areas; E5 is deleted/unused. Unknown statuses are preserved and reported, not mistaken for files or free records.
- 1–8: filename, 9–11 extension; lower 7 bits are characters, space padded. High bits carry attributes (notably extension bit 7 for read-only, system, archive). Key files by partition, user area and 11 normalized name bytes; retain original raw attributes. Avoid unsafe host paths and invalid names.
- 12: low 5 extent bits (EX), 13: byte count/implementation-specific S1, 14: high 6 extent bits (S2), 15: record count (RC).
- 16–31: allocation pointers. For DSM <= 255, sixteen single-byte pointers; otherwise eight little-endian 16-bit pointers. Zero is an absent pointer, not a file data block. Range-check every pointer; reject collisions, duplicate allocation, overlap with reserved blocks, and pointers outside the partition.

Logical extent number E = (EX & 0x1F) | ((S2 & 0x3F) << 5). Logical extent is 16 KiB. Physical directory entry can cover multiple logical extents; group by E & ~EXM, not sequential raw extent numbers. The entry's recorded length in bytes is ((E & EXM)*128 + RC)*128; RC is 0..128. Entry's start offset in the file is (E & ~EXM)*16384. Validate against the pointer capacity, allocation and expected continuity; unsupported sparse layouts should be reported instead of silently returning inaccurate content. Respect exact record counts, not entire allocated blocks. Validate ordering and duplicate physical extent groups. Directory allocation entries are independent of file user area. Headerless EOF is record-granular.

## +3DOS file header

A valid 128-byte header has:
- bytes 0–7 ASCII PLUS3DOS; byte 8 = 0x1A;
- bytes 9–10 issue/version;
- bytes 11–14 unsigned 32-bit total length including header;
- bytes 15–22 BASIC metadata (type, 16-bit data length, type-specific parameters);
- remainder to 126 reserved;
- byte 127 sum of bytes 0..126 modulo 256.

Check signature, checksum and total length >=128 and <= bytes represented by extents. Headered raw export includes the original header and data up to declared total length. An explicitly selected payload-only export may omit the header. Headerless files use the represented record count, and exact final byte count is not generally established. A header-like invalid signature/checksum must be reported as a warning, not silently rewritten; distinguish invalid header from a valid headerless file. Use 32-bit outer length; never truncate to 16-bit BASIC data length. Test exactly 65,536 bytes as well as one byte below/above, and headered files with payload and total lengths crossing the boundary.

## Validation

Phase 1 must read the directory and reconstruct file data without touching the source. Compare byte hashes using complete validated headered bytes or record-rounded headerless bytes. Test CP/M user areas, both pointer widths, EXM, multiple extents, full partitions, malformed data, allocation conflicts and header errors. Later write operations preserve attributes and unknown fields; ensure free space and all directory entries before writing, stage mutations, and read back before committing.

See [provenance](PROVENANCE.md) for the original format references and other implementation evidence.
