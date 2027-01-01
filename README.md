# ZX-3e-CF-Manager

An open-source Windows utility for creating, managing and editing ZX Spectrum +3e CF cards and disk images, supporting both 8-bit and 16-bit IDE interfaces, IDEDOS partitions and +3DOS file transfers.

**Status:** early development; experimental read-only engine, not yet a release or a working disk writer.

The initial target is a ZX Spectrum +2A with +3e ROMs and a simple Z80-mounted 8-bit IDE/CF interface. The design also supports conventional 16-bit interfaces. The project is a new implementation, not a fork of an existing utility.

## Development plan

1. Read and validate disk images; list partitions and files; export data without modifying the original.
2. Implement safe file/partition editing and image creation and conversion.
3. Develop a native Windows 11 GUI.
4. Add physical CF-card access, separately gated and verified on real hardware.
5. Evaluate optional Workbench catalogue handling and additional file formats.

The initial implementation target is C# on .NET 10, with a cross-platform core and CLI and a Windows WPF GUI planned later. The initial reader builds on Windows and Linux; a native GUI is not implemented.

## Documentation

- [Technical specification](docs/TECHNICAL_SPECIFICATION.md)
- [IDEDOS and image format](docs/IDEDOS_FORMAT.md)
- [+3DOS filesystem format](docs/PLUS3DOS_FORMAT.md)
- [Regression tests and original-image baseline](docs/REGRESSION_TESTS.md)
- [Roadmap](docs/ROADMAP.md)
- [Folder export and future import workflow](docs/FOLDER_WORKFLOW.md)
- [Initial validation results](docs/VALIDATION_RESULTS.md)
- [Provenance and acknowledgements](docs/PROVENANCE.md)
- [Development instructions](AGENTS.md)

The original reference images and any third-party Spectrum software are intentionally kept outside this public repository. Tests in the public repository must generate their own original, synthetic data.

## Licence

Original project contributions are licensed under the GNU General Public License, version 3 or (at your option) any later version (SPDX: GPL-3.0-or-later). See [LICENSE](LICENSE). Any future third-party material must retain applicable notices and be documented before inclusion.

The project is independent of the original ZX Spectrum and +3e developers and is not an official distribution of their software.

## Experimental read-only CLI (development branch)

The initial code targets .NET 10. To build and test from this branch:

```sh
dotnet build src/CLI/Zx3e.Cli.csproj --configuration Release
dotnet run --project tests/SmokeTests/Zx3e.SmokeTests.csproj --configuration Release
dotnet run --project src/CLI/Zx3e.Cli.csproj -- inspect path/to/image.hdf
dotnet run --project src/CLI/Zx3e.Cli.csproj -- scan path/to/image.hdf --hash
dotnet run --project src/CLI/Zx3e.Cli.csproj -- extract path/to/image.hdf 1 0 EXAMPLE.BIN path/to/new-export.bin
dotnet run --project src/CLI/Zx3e.Cli.csproj -- unpack path/to/image.hdf path/to/new-folder
dotnet run --project src/CLI/Zx3e.Cli.csproj -- template path/to/image.hdf path/to/new-template
```

The CLI outputs JSON for inspect/scan. The unpack command exports live +3DOS files into partition/user folders with a versioned manifest; template creates a matching empty layout. A full logical unpack/repack regression is planned for Phase 2. No repacker is implemented yet. Export writes a **new ordinary host file** only (explicit path; refuses existing destinations). The image is opened read-only. No input-image mutation, CF device access, GUI, image creation or partition edits have been implemented. The first implementation remains experimental. The genuine-image regression has passed on Linux and the project owner's Windows 11 PC, in addition to Windows/Linux synthetic CI tests. Additional negative/boundary tests and review remain before enabling image mutations.
