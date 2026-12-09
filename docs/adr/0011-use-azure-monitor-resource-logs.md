# Send Container Apps logs through Azure Monitor

Container Apps diagnostic settings route resource logs into the workspace's resource-specific ContainerAppConsoleLogs and ContainerAppSystemLogs tables. The legacy collector creates _CL tables that cannot be migrated when they contain service-owned columns such as _timestamp_d.
