# Provenance and acknowledgements — draft 0.1

ZX-3e-CF-Manager is a new, independent implementation of documented disk formats. No legacy application source has been imported at project inception. Research included reading existing public source code and examining user-provided images. This is not a claim of a formal clean-room process.

## Original specifications and prior art

- **Garry Lancaster** — +3e ROMs, IDEDOS and original software documentation: https://worldofspectrum.org/zxplus3e/software.html . Credit for the +3e extensions and interface.
- **Jarek Adamski** — IDEDOS disk layout documentation, dated 24 June 2003, including byte-width detection, partition records and a worked shared-disk example: http://zxvgs.yarek.com/en-idedos.html . A user-provided PDF capture was consulted.
- **Sinclair / Amstrad ZX Spectrum +3 documentation** — +3DOS and CP/M filesystem and BASIC header conventions. Use the original technical documentation as format reference, not copied ROMs or copyrighted manual text.
- **Miguel Ángel Rodríguez Jódar (McLeod/IdeaFix)** — 3e v0.5alpha/v0.6 and hdf2hdf256 (https://github.com/mcleod-ideafix/3e ; prior user fork https://github.com/ChrisGPlugs/zx-3e). Valuable partition/file workflow and storage-format reference; newer repository declares GPL v3, older fork's precise grant needs review before reuse. Audit identified interleaved RAW detection limitations, packed capacity reporting and 64 KiB import concerns.
- **SpecHDDFileEditor contributors (spodula)** — https://github.com/spodula/SpecHDDFileEditor ; Apache-2.0 source, comprehensive image/partition editor and design reference. Audited Windows backend restrictions on direct raw writes and dependence on WMIC. Confirm exact version and relevant notices if any material is later integrated.
- **Edward Cree** — https://github.com/ec429/idedosfs ; the C file headers grant GPL-2.0-or-later. Separate IDEDOS and +3DOS filesystem layers and 8-bit interleaving are useful independent evidence. Its own documentation notes ENOSPC and header-copy problems; source review also highlighted boundary/extent/pointer concerns.
- **Strowsaw and DriveImage** — historical Windows utilities reviewed for user workflow. Their availability or licence does not grant permission to copy code/interface assets. DriveImage's Charea DOS initialization is not an IDEDOS formatter.

## User-supplied reference material

The Workbench 2.3 full and Vacio images in 8-bit and 16-bit layouts and software8.hdf were inspected read-only. They demonstrate geometry, layout, directory structures and matching logical file content. These are not project assets, are not distributed with the repository, and are not assumed to be freely redistributable. Their original source and rights remain with their respective creators. We thank the creators and maintainers of the reference images.

## Licensing and implementation

Original project code and documentation are intended under GPL-3.0-or-later; the full GPL v3 text is in LICENSE. Reference use is not a licence grant for external code. Review each dependency or copied/adapted file individually; record exact revision, original licence, author, changes, applicable notices and compatibility before incorporation. No GPL-2.0-only or otherwise incompatible code may be incorporated without additional permission. Apache-2.0 and GPL-2.0-or-later may generally be incorporated into a GPLv3 project while complying with their terms. Do not relicense unrelated third-party material.

Design and documentation have been prepared collaboratively with Chris Grandin and AI assistance from ChatGPT. Credits should be updated as the project evolves.
