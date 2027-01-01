# Roadmap

- [x] Phase 0: investigate legacy utilities and inspect genuine reference images.
- [x] Phase 0: create a new repository, licence and draft technical/provenance documentation.
- [ ] Phase 1: implement read-only HDF/RAW storage and IDEDOS partition parser with checked offsets and tests.
- [ ] Phase 1: implement +3DOS directory/extent parser and validated file extraction/hashing.
- [ ] Phase 1: provide CLI inspect/list/validate/export commands and automated synthetic tests.
- [ ] Phase 1 gate: verify all five genuine image baseline counts/hashes; verify no changes to inputs; test on Windows 11.
- [ ] Phase 2: stage image mutations, import/rename/delete files, create/format partitions, create/convert disk images. Validate and fail safely on full/corrupt media.
- [ ] Phase 2 gate: reproduce logical content from matching full/empty fixtures and pass image round-trip tests.
- [ ] Phase 3: modern native WPF GUI, error/progress display, browse/drag-and-drop and validation.
- [ ] Phase 4: separate safety review, physical CF enumeration/read/backup; only then explicit, gated write and read-back on sacrificial hardware.
- [ ] Phase 5: investigate Workbench catalogue support, other ZX formats, batch operations and release packages.

Phases are gated by evidence rather than dates. No destructive tests on workstation drives. The first release milestone is read-only; physical writes are a later separate milestone.
