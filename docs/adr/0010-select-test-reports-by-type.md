# Select test reports by type

Microsoft.Testing.Platform produces merged and per-project reports. Choose the preferred report independently for each type and retain individual reports when a failed test process exits before merging. Use the coverage files directly in the results directory because recursive collection would also select the attachment copies. Hosted builds prune preloaded Docker images to make room for Dapr and Aspire dependencies. Disk reports include unique and shared layer sizes because the image list double-counts shared layers.
