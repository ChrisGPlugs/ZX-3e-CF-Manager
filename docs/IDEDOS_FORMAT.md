# IDEDOS and disk image format — working notes (draft 0.1)

All byte offsets below are zero-based; all multibyte fields are little endian. Verify against primary documentation and fixtures. A physical address (ATA sector), usable byte stream and logical sector are different units.

## HDF and RAW layouts

HDF magic bytes at 0x00: ASCII RS-IDE followed by 0x1A. Byte 0x07: version 0x10 (1.0) or 0x11 (1.1). Byte 0x08 bit 0: packed half-sector flag. Bytes 0x09–0x0A: unsigned offset to disk data. Never infer the data offset solely from version; the supplied v1.0 examples use 128, and synthetic v1.1 tests exercise a larger offset. Validate the header/offset and all data accesses. The ATA identify information starting at 0x16 can supply a geometry hint; the IDEDOS system entry is authoritative for partition addressing.

| Layout | Stored bytes/address | Usable bytes/address | Useful-byte mapping (relative to data offset) |
|---|---:|---:|---|
| Full 16-bit | 512 | 512 | n |
| Packed 8-bit HDF | 256 | 256 | n |
| Interleaved 8-bit HDF or RAW | 512 | 256 | 2*n (low byte of each 16-bit word) |

For an 8-bit interface a logical IDEDOS sector of 512 usable bytes occupies two ATA sector addresses. For 16-bit it occupies one. HDF header is not present in RAW. The packed flag is not the only indicator of 8-bit mode; full-sector images can contain interleaved data. Probe the normalized signature, verify the table structure and geometry, and reject ambiguous candidates. Do not assume the unused high bytes are zero; preserve them in a future in-place editor, and define explicit policy for conversion. Never write packed bytes directly as a PC physical image without proper expansion.

At the initial ATA address check for PLUSIDEDOS in contiguous or alternating bytes. Some shared disks use cylinder 0, head 1, sector 1; candidate detection must respect geometry, confirm the declared system location and retain the prefix/other systems. For an ordinary table, system entry begins at useful byte 0. A raw packed byte stream without HDF header is ambiguous and should only be added with an explicit mode. Files with unsupported formats are errors, not invitations to initialize.

## Partition table

The table is a linear sequence of 64-byte records in the system partition. Names are 16 bytes, generally space-padded and case-insensitive. Read raw bytes and preserve unknown metadata; display safely.

| Offset (hex) | Length | Meaning |
|---|---:|---|
| 00 | 16 | Name |
| 10 | 1 | Type |
| 11 | 2 | Starting cylinder |
| 13 | 1 | Starting head |
| 14 | 2 | Ending cylinder |
| 16 | 1 | Ending head (inclusive) |
| 17 | 4 | Largest logical sector number (inclusive, zero-based) |
| 1B | 5 | Type-specific |
| 20 | 32 | Type-specific |

System partition type 0x01, name PLUSIDEDOS padded to 16 bytes, first record. Its fields at record offset 0x20 (uint16 cylinders), 0x22 (heads), 0x23 (sectors/track), 0x24 (uint16 sectors/cylinder), and 0x26 (uint16 largest table index). Other type-specific fields are preserved rather than reinterpreted without evidence. Number of table slots = largest index + 1. Validate length against the declared system range; handle 129 slots in the Workbench samples.

For CHS with h heads and s physical sectors per track:
- start ATA index = (startCylinder*h + startHead)*s.
- end ATA index exclusive = (endCylinder*h + endHead + 1)*s.
- useful allocated span = (end-start)*usableBytesPerAddress.
- declared logical byte length = (largestLogicalSector+1)*512.

Use checked 64-bit arithmetic. Both start and end must be inside the declared medium, with valid heads and cylinders. Logical size must not exceed useful physical span; it may be smaller due to unused track bytes. Partition overlaps are errors; unclaimed ranges are not automatically allocatable. The original documentation includes an intentionally shorter boot-file region, not just alignment padding; do not require capacity equality. Some documentation prose contains numerical inconsistencies; prefer field bytes and validated arithmetic.

## Partition types

| Hex | Type |
|---|---|
| 00 | Unused table slot |
| 01 | IDEDOS system |
| 02 | Swap |
| 03 | +3DOS |
| 04 | CP/M (physical geometry variant) |
| 05 | Boot file |
| 10 | MS-DOS |
| 20 | UZI(X) |
| 30–32 | Other disk-image types |
| FE | Bad/reserved space |
| FF | Free space |

Only type 03 is a writable filesystem candidate in a later phase. Do not treat FE as free despite ambiguity in one historical worked example. Preserve unsupported types and do not allocate them. Type 03 XDPB begins at 0x20; provisional assigned-drive field at 0x3C (verify additional mapping semantics). Only display known valid mapping values; preserve raw byte.

## Observed compatibility cases

- 8-bit Workbench geometry 7745/16/63, 7,806,960 ATA sectors; packed bytes 1,998,581,760; physical RAW expansion 3,997,163,520. First data partition spans ATA 63..65645 inclusive; declared last logical sector 32790; usable track span 16,789,248 bytes, logical 16,788,992 bytes. The extra 256 bytes are not file capacity.
- 16-bit Workbench geometry 15008/2/128, 3,842,048 sectors; physical bytes 1,967,128,576. First data partition starts at LBA 128; logical capacity 16,777,216 bytes. Both supplied 16-bit HDF files contain 128 trailing zero bytes beyond the declared data; allow the known read-only case with warning, never silently write/normalize it.
- Small packed software8 geometry 40/8/32, 10,240 physical addresses. 2 MiB data partition starts LBA 32, logical last 4095; table contains 8 slots. 
- 59 empty data partitions in each Workbench Vacio image have directories fully E5; the 8-bit variant also has 512 E5 bytes just after the directory. Treat as observation, not a format requirement. Some unallocated data contains remnants; do not interpret it as live files.

## References

See [provenance](PROVENANCE.md) for the original IDEDOS documentation and independent implementations. 
