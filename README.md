# ZX-3e-CF-Manager

An open-source Windows utility for creating, managing and editing ZX Spectrum +3e CF cards and disk images, supporting both 8-bit and 16-bit IDE interfaces, IDEDOS partitions and +3DOS file transfers.

**Status:** early development; not yet a release or a working disk writer.

The initial target is a ZX Spectrum +2A with +3e ROMs and a simple Z80-mounted 8-bit IDE/CF interface. The design also supports conventional 16-bit interfaces. The project is a new implementation, not a fork of an existing utility.

## Development plan

1. Read and validate disk images; list partitions and files; export data without modifying the original.
2. Implement safe file/partition editing and image creation and conversion.
3. Develop a native Windows 11 GUI.
4. Add physical CF-card access, separately gated and verified on real hardware.
5. Evaluate optional Workbench catalogue handling and additional file formats.

The initial implementation target is C# on .NET 10, with a cross-platform core and CLI and a Windows WPF GUI planned later. No installation or runtime support is claimed yet.

## Documentation

- [Technical specification](docs/TECHNICAL_SPECIFICATION.md)
- [IDEDOS and image format](docs/IDEDOS_FORMAT.md)
- [+3DOS filesystem format](docs/PLUS3DOS_FORMAT.md)
- [Regression tests and original-image baseline](docs/REGRESSION_TESTS.md)
- [Roadmap](docs/ROADMAP.md)
- [Provenance and acknowledgements](docs/PROVENANCE.md)
- [Development instructions](AGENTS.md)

The original reference images and any third-party Spectrum software are intentionally kept outside this public repository. Tests in the public repository must generate their own original, synthetic data.

## Licence

Original project contributions are licensed under the GNU General Public License, version 3 or (at your option) any later version (SPDX: GPL-3.0-or-later). See [LICENSE](LICENSE). Any future third-party material must retain applicable notices and be documented before inclusion.

The project is independent of the original ZX Spectrum and +3e developers and is not an official distribution of their software.
