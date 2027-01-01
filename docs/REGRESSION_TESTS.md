# Regression test plan — draft 0.1

Baseline observations were established using independent read-only inspection scripts before project creation. The initial C# genuine-image suite subsequently passed on Linux and the project owner's Windows 11 PC; see [validation results](VALIDATION_RESULTS.md) for exact revision and remaining gates. Keep real reference images in a private local fixture directory outside Git; public CI generates synthetic fixtures from code. Do not publish existing files, ROMs or disk-image contents.

## Genuine image baseline

All five HDF files are v1.0 with data offset 128. Names refer to extracted HDFs.

| Fixture | Mode | CHS | Image bytes | +3DOS partitions | Files | Active directory extents | Valid headers | Headerless | Multi-extent files |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| Workbench2.3_4Gb_8Bits.hdf | packed 8 | 7745/16/63 | 1998581888 | 61 | 8322 | 8409 | 8023 | 299 | 58 |
| Workbench2.3_4Gb_8Bits_Vacio.hdf | packed 8 | 7745/16/63 | 1998581888 | 61 | 199 | 199 | 198 | 1 | 0 |
| Workbench2.3_2Gb_16Bits.hdf | full 16 | 15008/2/128 | 1967128832 | 61 | 8322 | 8409 | 8023 | 299 | 58 |
| Workbench2.3_2Gb_16Bits_Vacio.hdf | full 16 | 15008/2/128 | 1967128832 | 61 | 199 | 199 | 198 | 1 | 0 |
| software8.hdf | packed 8 | 40/8/32 | 2621568 | 1 | 22 | 76 | 19 | 3 | 5 |

All five had no detected overlapping active CHS ranges, out-of-range or duplicate file block pointers during initial inspection. Workbench: table slots 129, active types 01 x1, 03 x61, FF x1, 00 x66. Small image: 8 slots, 01 x1, 03 x1, FF x1, 00 x5. Both Vacio images have 199 files (120 in OCTOCOM and 79 in sistema); 59 other partitions empty. Within each interface mode the full and empty partition tables and HDF headers are byte-identical. Of their 199 common files, 140 match, 59 differ (sistema .DAT files). They are Workbench data; catalogue behavior is a separate investigation.

Cross-mode populated comparisons: all 8,322 keyed files match SHA-256 of logical file bytes (validated complete plus3 header + declared bytes; headerless record-rounded bytes); same extent summary. Cross-mode Vacio comparisons: all 199 match. Directory record ordering may differ, so don't require raw partition equality. Both 16-bit images have 128 extra zero bytes beyond geometry; read with warning. Assert byte-identical input hashes before/after all read-only tests.

### Whole-image SHA-256

Use these to verify local fixture identity without publishing data:
- 4Gb_8Bits: 123ba5eb05ed22af4da79bb98a070250e9007d87df8781ca16ef2e827e134a7b
- 4Gb_8Bits_Vacio: 02d85d2413678b0a607a1f4e98da15a1e2b3e24d218fecbdbaa82498f95caaab
- 2Gb_16Bits: 41058c1d666828235f722ceeb8ebef9bf521b879c35df807ac625c338bcd826b
- 2Gb_16Bits_Vacio: 166cdc2bda6b9b2684f13ac995cd8635c697528e0ee1d6e90e8b0d754fab945c
- software8: 361586520fb221bb47a2e531aa7c4663e798a051afc51645a0db7dd704d81c06

## Synthetic tests (public, generated)

| ID | Case / expected result |
|---|---|
| S01 | HDF 1.0 full 512, packed 256, HDF interleaved low-byte 512: detect layouts, equivalent logical bytes |
| S02 | HDF 1.1 non-128 header offset; honor actual offset |
| S03 | RAW full and interleaved; both equivalent content, no HDF magic |
| S04 | Malformed magic/header offset/version/truncated media: reject; HDF trailing 128 zero-byte known case: warn |
| S05 | System table at head 0, then valid shared-disk head 1; preserve prefix, detect ambiguity |
| S06 | CHS arbitrary valid geometry incl. 128 SPT, odd-sector track rounding, declared shorter logical size; no half-size error |
| S07 | Invalid CHS, unsupported type, bad/free distinction, table beyond bounds, overlap, arithmetic overflow |
| S08 | Both allocation pointer widths; directory reservation with AL0/AL1; reserved tracks |
| S09 | Multi-extent files with nonzero EXM; CP/M user areas, 8.3 names, attributes; physical extent groups |
| S10 | Headered checksum and total length; headerless rounded records; invalid checksum/length reported |
| S11 | Invalid/repeated pointers, allocation in directory, duplicate extent groups, sparse/truncated file; no successful partial read |
| S12 | Zero-length file, 65535/65536/65537-byte data, exact boundary lengths; no 16-bit wrap |
| S13 | Read-only invariant, hash before/after; no physical devices; reject unsafe paths on host export |

## Later mutation tests

Create blank images; compare generated geometry/metadata against validated examples without assuming formatting fill is mandatory. Import, export, rename, delete, duplicate names across users, full directory/full disk and rollback on failure. Convert across interface layouts with adjusted geometry; distinguish simple re-encoding of an 8-bit disk from geometry-changing 8-to-16-bit migration. Never assume a byte-identical 8/16-bit partition table after migration. Preserve unknown regions and file metadata; maintain or explicitly exclude Workbench catalogue regeneration.

## Physical device gate

Run only after Phase 1 and 2 image gates. Windows enumeration/revalidation tests (mock device backend, simulated system disk, detachable media identity changes, ambiguous identity, denied lock/elevation). A real sacrificial card is separately approved and positively identified; confirm boot/system disk exclusion and fail closed before any write. Backup, write, flush/read back, compare image, then Spectrum boot/load/save test. Never exercise real block device writes in CI.

## Phase 2 new-image packer tests

Synthetic round trips across all supported source layouts, exact file metadata and record lengths, user areas and escaped raw names; full data/directory refusal, safe path validation, malformed manifest/header rejection, shared-disk refusal, immutable original and no overwrite/partial output; template additions including zero-length and record-rounded files, explicit edited import. Private tests pack and independently compare each of the five genuine fixtures with the original. Compare logical equality and report whole-image hash differences rather than claiming a bit-identical clone. Owner emulator check: repeat Manic Miner loading from a rebuilt HDF before hardware trials.
