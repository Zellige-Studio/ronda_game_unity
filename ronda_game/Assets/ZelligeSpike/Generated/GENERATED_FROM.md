# Generated Schema classes (U-2 spike)

`RondaRoomState.cs` and `SeatState.cs` are generated; do not edit them by hand.

- Source: `Zellige-server/src/rooms/schema/RondaRoomState.ts` at server commit `bbf587e`
- Generator: the server's own `@colyseus/schema` 5.0.51 `schema-codegen` (run read-only from the server repository)
- Command (run in `Zellige-server/`, 2026-12-02):

```
node node_modules/@colyseus/schema/bin/schema-codegen src/rooms/schema/RondaRoomState.ts --csharp --namespace Zellige.Spike.Generated --output <unity>/ronda_game/Assets/ZelligeSpike/Generated
```

Regenerate whenever the server Schema changes; a mismatch makes the SDK leave the room with `SCHEMA_MISMATCH`.
