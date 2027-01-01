# Development instructions for humans and coding agents

Read the specification, format notes, regression plan and provenance before editing the storage/filesystem layers. Treat the format documents as an initial working specification; if evidence contradicts them, record the evidence and revise the specification and tests together.

- Implement original C# code targeting .NET 10. Keep the core platform-independent, with separate CLI, tests and future Windows-specific UI/device adapter.
- Work in small, reviewable changes. Do not add features out of order: Phase 1 is read-only, including export to a separate host file. No physical-device access or image writes in Phase 1.
- Never open input images with write access. Validate all arithmetic using checked 64-bit offsets, all structures against their enclosing ranges, and all stream reads for completeness. Do not silently repair, guess, truncate or return successful partial operations.
- Treat HDF storage width, interface mode, physical ATA address, IDEDOS logical sector and CP/M record as distinct. Do not hardcode 63 sectors/track, a 128-byte HDF header, 256-byte logical sectors or a fixed +3DOS allocation block size.
- Do not assume CP/M user area 0 or extent number 0; respect EXM, directory reservation, block pointer widths, file attributes and headerless record rounding. Unknown/reserved partition types and bytes are not free space.
- Preserve the reference image originals. Private fixtures belong outside the Git tree; public tests should generate synthetic data only. Never commit HDF/RAW/CF dumps, game files, ROMs or copyrighted samples; never pull protected game assets from the web.
- Never use the host environment's block devices or assume that removable media is safe. In future physical-device work, explicitly exclude Windows system/boot disks, require stable device identity and fresh revalidation immediately before writing, preview target size and destructive byte range, require explicit user confirmation, refuse ambiguity, support backup and read-back verification. Do not run destructive physical tests in CI.
- Record provenance and source licence for dependencies and imported code before including them. This project is an independent implementation informed by reviewed references, not a formal clean-room process.
- Run relevant automated tests (including malformed and boundary inputs) before claiming a feature works. Distinguish synthetic, genuine-image and hardware results; do not report tests as passed if not executed. Test the read-only invariant by comparing input SHA-256 before and after.
- Use GPL-3.0-or-later SPDX notices on new original source. Preserve the existing licence text. No secrets, personal data, local paths, large reference binaries or generated build output in commits.
- Update README and roadmap when a milestone changes. GUI and physical writes remain out of scope until the image-based gate passes.
