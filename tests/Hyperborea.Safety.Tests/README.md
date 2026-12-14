# Safety checks

Run after building the plugin. Pass the repository root and optionally the exact DLL to inspect:

```powershell
dotnet run --project tests/Hyperborea.Safety.Tests -- . Hyperborea/bin/Debug/HyperboreaCN.dll
```

The checks cover synthetic heartbeat buffers, opcode selection, recovery configuration, territory labels and per-request crash acknowledgements. When a DLL path is supplied, its flight-hook contract is inspected through PE metadata without loading or executing the plugin.

These tests do not verify game rendering, actual task initialization, UI appearance or account safety. Historical crash reports are warnings, not a comprehensive compatibility list.
