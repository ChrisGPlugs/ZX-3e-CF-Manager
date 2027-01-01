# Testing

See [regression plan](../docs/REGRESSION_TESTS.md). SmokeTests is a dependency-free console test harness. It creates synthetic HDF and RAW images in a fresh temporary directory, checks normalized layouts, allocation pointer widths, multi-extent extraction and selected corruptions, and deletes its temporary files. It verifies the source bytes stay unchanged. More cases remain in the regression plan.

Run: `dotnet run --project tests/SmokeTests/Zx3e.SmokeTests.csproj --configuration Release`

Keep genuine reference images outside the repository. CI must not access or modify physical disks. Synthetic test execution does not establish genuine-image or hardware success.

## Genuine-image regression runner (private)

Extract the five original reference images into a separate local folder using their original HDF filenames (see regression plan). No files are sent anywhere. This program compares the local whole-image SHA-256 baseline, geometry, file counts, extents and complete logical file hashes across matching 8-bit and 16-bit images. It verifies the source image hash before and after each normal scan and returns nonzero on failures. Input images are opened read-only. It reads several gigabytes so please allow time.

From the repository:
`dotnet run --project tests/ReferenceTests/Zx3e.ReferenceTests.csproj --configuration Release -- "C:\path\to\reference-images"`

The Windows CI development artifact includes a self-contained executable with the same functionality. Extract the artifact and run:
`ReferenceTests\Zx3e.ReferenceTests.exe "C:\path\to\reference-images"`

No genuine-image results are claimed until the runner executes with the private inputs. A normal CI run only compiles this runner.
