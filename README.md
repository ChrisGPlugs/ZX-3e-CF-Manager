# ZX-3e-CF-Manager

An open-source Windows utility for creating, managing and editing ZX Spectrum +3e CF cards and disk images, supporting both 8-bit and 16-bit IDE interfaces, IDEDOS partitions and +3DOS file transfers.

**Status:** early development; experimental Phase 2 folder-to-HDF packer development branch. No production release, existing-image or physical-device writes.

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
- [Folder export and pack workflow](docs/FOLDER_WORKFLOW.md)
- [Initial validation results](docs/VALIDATION_RESULTS.md)
- [Provenance and acknowledgements](docs/PROVENANCE.md)
- [Development instructions](AGENTS.md)

The original reference images and any third-party Spectrum software are intentionally kept outside this public repository. Tests in the public repository must generate their own original, synthetic data.

## Licence

Original project contributions are licensed under the GNU General Public License, version 3 or (at your option) any later version (SPDX: GPL-3.0-or-later). See [LICENSE](LICENSE). Any future third-party material must retain applicable notices and be documented before inclusion.

The project is independent of the original ZX Spectrum and +3e developers and is not an official distribution of their software.

## Experimental CLI (Phase 2 development branch)

The initial code targets .NET 10. To build and test from this branch:

```sh
dotnet build src/CLI/Zx3e.Cli.csproj --configuration Release
dotnet run --project tests/SmokeTests/Zx3e.SmokeTests.csproj --configuration Release
dotnet run --project src/CLI/Zx3e.Cli.csproj -- inspect path/to/image.hdf
dotnet run --project src/CLI/Zx3e.Cli.csproj -- scan path/to/image.hdf --hash
dotnet run --project src/CLI/Zx3e.Cli.csproj -- extract path/to/image.hdf 1 0 EXAMPLE.BIN path/to/new-export.bin
dotnet run --project src/CLI/Zx3e.Cli.csproj -- unpack path/to/image.hdf path/to/new-folder
dotnet run --project src/CLI/Zx3e.Cli.csproj -- template path/to/image.hdf path/to/new-template
dotnet run --project src/CLI/Zx3e.Cli.csproj -- pack path/to/new-folder path/to/new.hdf
dotnet run --project src/CLI/Zx3e.Cli.csproj -- compare path/to/original.hdf path/to/new.hdf
```

The CLI outputs JSON for inspect/scan. Unpack exports live +3DOS files into partition/user folders and a versioned manifest; template creates an empty matching layout. Pack creates a **new ordinary HDF file only**, using manifest geometry, partition records and source layout, and verifies the rebuilt filesystem before publication. Compare checks original/rebuilt partition records and per-file logical data/header/attribute/record hashes; whole-image byte identity is reported separately. Normalized HDF creation does not preserve original header bytes, allocation order, slack or deleted/free-sector content. For an unpacked folder, changed, missing or additional files are refused by default; pass `--allow-changes` to import intentional edits. Templates accept new compatible 8.3 files. No existing-image mutation, CF device access, GUI, geometry conversion or partition edits are implemented. See [folder workflow](docs/FOLDER_WORKFLOW.md) for limits. Phase 1 review and Phase 2 qualification remain separate gates.
