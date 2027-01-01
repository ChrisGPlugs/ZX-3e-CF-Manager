# Validation results

## Phase 1 initial reader — 2027-01-01

Tested source commit: [77b7727](https://github.com/ChrisGPlugs/ZX-3e-CF-Manager/commit/77b77274740a77ecf902efb25ecac509c8aae309).

### CI

[Read-only engine CI run 53149933818](https://github.com/ChrisGPlugs/ZX-3e-CF-Manager/actions/runs/53149933818) completed successfully. Both Ubuntu and Windows jobs built the CLI and reference-test runner, and executed the generated-image smoke tests successfully. Linux and Windows self-contained development artifacts were produced. The Linux test artifact ZIP was downloaded and its SHA-256 verified against the CI artifact digest `217236739a9fc4fb0594c74b32a4844943678defde1beaf4a1be2b4761dcc5c7` before local execution.

### Private genuine-image regression

The compiled Linux reference runner was executed locally against the user's five original extracted HDF files (not uploaded to GitHub). Exit status 0.

| Fixture | +3DOS partitions | Files | Active extents | Source SHA-256 unchanged | Result |
|---|---:|---:|---:|---|---|
| Workbench2.3_4Gb_8Bits | 61 | 8322 | 8409 | Yes | PASS |
| Workbench2.3_4Gb_8Bits_Vacio | 61 | 199 | 199 | Yes | PASS |
| Workbench2.3_2Gb_16Bits | 61 | 8322 | 8409 | Yes | PASS |
| Workbench2.3_2Gb_16Bits_Vacio | 61 | 199 | 199 | Yes | PASS |
| software8 | 1 | 22 | 76 | Yes | PASS |

For each image the runner also verified expected geometry, HDF mode, whole-image SHA-256 identity, valid-header/headerless counts and multi-extent file counts. The two cross-layout comparisons passed: **8,322/8,322** populated files and **199/199** Vacio files matched logical byte SHA-256, length, extent count and header status.

### Windows 11 genuine-image regression (user-reported)

On 2027-01-01 the project owner ran the Windows self-contained reference runner from the supplied CI development package against the same five original HDF fixtures on Windows 11 and supplied the complete PowerShell output. The following results were reported:

| Fixture | +3DOS partitions | Files | Active extents | Source SHA-256 unchanged | Result |
|---|---:|---:|---:|---|---|
| Workbench2.3_4Gb_8Bits | 61 | 8322 | 8409 | Yes | PASS |
| Workbench2.3_4Gb_8Bits_Vacio | 61 | 199 | 199 | Yes | PASS |
| Workbench2.3_2Gb_16Bits | 61 | 8322 | 8409 | Yes | PASS |
| Workbench2.3_2Gb_16Bits_Vacio | 61 | 199 | 199 | Yes | PASS |
| software8 | 1 | 22 | 76 | Yes | PASS |

Both cross-layout comparisons passed (8,322 populated and 199 Vacio files matched). The runner's final message was "PASS: all five genuine reference images and both cross-layout comparisons." The owner-run Windows test was not remotely executed or independently observed; the results are taken from the supplied output. No physical device was tested. The genuine-image baseline gate is now satisfied on both Windows 11 and Linux.

### Outstanding
- Complete remaining malformed/boundary and explicit device-path/host export safety test cases in the regression plan. Sparse files and unknown variants are intentionally unsupported, not assumed valid.
- Further review the draft implementation; no image/partition writes, physical CF operations or GUI implemented or tested.
- Do not treat this as a production release. The read-only image milestone is demonstrated; write operations require a separate safety and regression gate.

### Reproducing Windows local verification

Download the Windows development artifact from the CI run above while signed in to GitHub. Extract it into a normal local folder. Run the private reference test runner in PowerShell, from the extracted artifact folder, pointing at a directory containing the five original extracted HDFs:

```powershell
.\ReferenceTests\Zx3e.ReferenceTests.exe "C:\ZX-3e\ReferenceImages"
```

The executable is a development build, not an installer or a signed production release. No .NET SDK is needed for the self-contained artifact. All inputs remain read-only, and the runner does not access physical devices or upload the images. The artifact contains project code, licence/notices and binaries, no reference image content. CI artifacts expire according to the retention setting (14 days).

## Phase 1 folder export — 2027-01-01

Tested source commit: [dfcd376](https://github.com/ChrisGPlugs/ZX-3e-CF-Manager/commit/dfcd376ec5bcd59d26ed60d134f9663c6ae0e158).

[CI run 53152409849](https://github.com/ChrisGPlugs/ZX-3e-CF-Manager/actions/runs/53152409849) passed the Windows and Ubuntu build and synthetic smoke tests, including whole-image export, empty template generation, safe host names, collision handling and rejection of unsafe output paths. The Linux CLI artifact was downloaded and its ZIP SHA-256 verified against the CI digest `5cd67800726c939b3b46026dd2ad4d5802de2e725e91b324ecc5b719338fabff`.

The Linux CLI unpacked all five genuine private fixtures into new directories. Each manifest's source hash was checked against the known original SHA-256; the CLI also confirmed the source hash remained unchanged. A separate Python audit parser compared every exported file against the original filesystem bytes, length, header validity, original directory identity and file attributes, then checked for missing or extra output files.

| Fixture | Exported files | Result |
|---|---:|---|
| Workbench2.3_4Gb_8Bits | 8322 | PASS |
| Workbench2.3_4Gb_8Bits_Vacio | 199 | PASS |
| Workbench2.3_2Gb_16Bits | 8322 | PASS |
| Workbench2.3_2Gb_16Bits_Vacio | 199 | PASS |
| software8 | 22 | PASS |
| Total | 17064 | PASS |

Both cross-layout comparisons matched file contents and attributes (8,322 populated and 199 Vacio files). Empty template generation was also checked against software8: zero exported files, a manifest and an empty USER00 folder. Private fixtures, exported software and the private audit output were not uploaded to GitHub.

The project owner subsequently reported successful Windows 11 unpacking of software8 and the larger populated 8-bit Workbench image using the Windows development artifact. Extracted BAS files from software8 opened in an online BASIC viewer, and sampled Z80 snapshot files from Workbench opened in JSSpeccy. These are user-reported functional checks, not a comprehensive test of every extracted file; no unpack console logs or counts were supplied for these two tests. The earlier independent byte-level validation covers all five images. Further emulator and hardware testing remains outstanding. The HDF importer/repacker is not implemented. Phase 2 must rebuild a **new** image from the folder and manifest, then verify the original and rebuilt logical filesystem independently. A byte-identical HDF round trip is a separate future lossless-mode test, requiring preservation of non-file bytes and original allocation. See [folder workflow](FOLDER_WORKFLOW.md). No original image or physical drive writes were performed.

The owner also reported Manic Miner worked in the emulator after extraction. This is a functional spot check of the exported software; the repacked HDF is a separate future emulator test.

## Phase 2 normalized HDF packer — 2027-01-01

Tested source revision: [edff934](https://github.com/ChrisGPlugs/ZX-3e-CF-Manager/commit/edff9345d1e4d2f66b13d6e67eb1b8cf0b5506e9). The [Windows/Linux CI run 53162670185](https://github.com/ChrisGPlugs/ZX-3e-CF-Manager/actions/runs/53162670185) completed successfully on both platforms. Synthetic tests exercised all reader layouts, pack/compare, strict and edited modes, template additions, zero-length files, headerless padding, non-minimal recorded lengths, multi-extent/16-bit allocation pointers, escaped/colliding mapped names, full directory/disk, refusal of malformed headers, unsafe output and input paths, and source immutability. The Windows build is **ZX-3e-CF-Manager-image-packer-win-x64**. The Linux build ZIP was downloaded and its SHA-256 verified against the CI digest `e7b62b58f2c6f5aa5606bac9ae56f842f40ce5554e42e60dd3a721bf3a65f464`.

Using the compiled Linux CLI, all five previously unpacked private reference folders were packed into new normalized HDFs and read-back verified. The separate CLI compare command checked exact logical equality and unchanged original/rebuilt hashes. A pre-existing independent Python audit parser also compared original vs rebuilt partition table bytes, file identities, logical data hashes, validated header presence, recorded extent counts/lengths and first-extent (file-level) attributes. The original hashes matched the original export manifests. No reference files, rebuilt HDFs or extracted software were uploaded.

| Fixture | +3DOS partitions | Files matched | Original unchanged | Logical result |
|---|---:|---:|---|---|
| software8 | 1 | 22 | Yes | PASS |
| Workbench2.3_4Gb_8Bits | 61 | 8322 | Yes | PASS |
| Workbench2.3_4Gb_8Bits_Vacio | 61 | 199 | Yes | PASS |
| Workbench2.3_2Gb_16Bits | 61 | 8322 | Yes | PASS |
| Workbench2.3_2Gb_16Bits_Vacio | 61 | 199 | Yes | PASS |
| Total | 245 | 17064 | Yes | PASS |

Whole-HDF SHA-256 differs for all five normalized repacks as expected: allocation, unused/deleted/slack bytes and HDF headers are regenerated; the known 128-byte trailing zero region of the 16-bit sources is not included. File-level metadata includes recorded length even when the +3DOS declared length is smaller. The genuine software8 template also packed and scanned with one +3DOS partition and zero files.

Outstanding: owner-run Windows genuine-source pack/compare, reloading software from rebuilt images in an emulator (including Manic Miner), testing HDF directly in a compatible +3e emulator/ROM, broader edge-case/review work. No existing-image mutation or physical CF writing; Phase 2 and the Phase 1 merge gate remain under review. This is not a lossless clone or production release.
