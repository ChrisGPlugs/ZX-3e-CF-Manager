# Testing

See [regression plan](../docs/REGRESSION_TESTS.md). SmokeTests is a dependency-free console test harness. It creates synthetic HDF and RAW images in a fresh temporary directory, checks normalized layouts, allocation pointer widths, multi-extent extraction and selected corruptions, and deletes its temporary files. It verifies the source bytes stay unchanged. More cases remain in the regression plan.

Run: `dotnet run --project tests/SmokeTests/Zx3e.SmokeTests.csproj --configuration Release`

Keep genuine reference images outside the repository. CI must not access or modify physical disks. Synthetic test execution does not establish genuine-image or hardware success.
