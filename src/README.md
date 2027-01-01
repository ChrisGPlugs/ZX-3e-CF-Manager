# Source layout

- Core: portable read-only Storage, IDEDOS and Plus3DOS parser.
- CLI: headless inspect, scan and explicit host-file export.
- GUI (planned): Windows WPF; physical device integration deferred.

The first implementation is read-only for input images. There is no block-device access or disk writer.
