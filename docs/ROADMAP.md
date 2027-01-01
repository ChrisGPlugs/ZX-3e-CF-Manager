# Roadmap

- [x] Phase 0: investigate legacy utilities and inspect genuine reference images.
- [x] Phase 0: create a new repository, licence and draft technical/provenance documentation.
- [x] Phase 1: implement initial read-only HDF/RAW storage and IDEDOS partition parser with checked offsets and tests.
- [x] Phase 1: implement initial +3DOS directory/extent parser and validated file extraction/hashing.
- [x] Phase 1: provide initial CLI inspect/scan/extract commands (read-only validation) and automated synthetic tests.
- [x] Phase 1 genuine-image baseline: verify all five reference images, cross-layout file hashes and unchanged sources (Linux runner and owner-run Windows 11; see [validation results](VALIDATION_RESULTS.md)).
- [x] Phase 1: validate whole-image folder export and empty layout template (manifest and exported-byte hashes), including Windows path safety.
- [ ] Phase 1 remaining gate: review code and extend negative/boundary and device-path/host-export safety tests before enabling mutations.
- [ ] Phase 2 experimental branch: implement and qualify normalized fresh-HDF packing, template import and same-layout comparison (no existing-image edits).
- [ ] Phase 2: stage image mutations, import/rename/delete files, create/format partitions, create/convert disk images. Validate and fail safely on full/corrupt media.
- [ ] Phase 2 gate: unpack and repack the folder structure into a fresh HDF; verify partition/user/file/attribute and content-hash equality, including matching full/empty fixtures. Test byte-for-byte equality separately only for a future lossless preservation mode.
- [ ] Phase 3: modern native WPF GUI, error/progress display, browse/drag-and-drop and validation.
- [ ] Phase 4: separate safety review, physical CF enumeration/read/backup; only then explicit, gated write and read-back on sacrificial hardware.
- [ ] Phase 5: investigate Workbench catalogue support, other ZX formats, batch operations and release packages.

Phases are gated by evidence rather than dates. No destructive tests on workstation drives. The first release milestone is read-only; physical writes are a later separate milestone.
