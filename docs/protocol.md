# Protocol: impostor

Impostor serves the Among Us HTTP matchmaker API alongside the Hazel UDP game protocol.

## HTTP matchmaker endpoints

| Method & Path | Handler | Notes |
| --- | --- | --- |
| `POST /api/user` | `TokenController.GetToken` | Returns a Base64-encoded JSON token `{"Content":{"Puid","ClientVersion","ExpiresAt"},"Hash"}`. `ExpiresAt` is set to `DateTime.UtcNow.AddHours(24)` (UTC ISO 8601) so clients that validate `Content.ExpiresAt >= DateTime.UtcNow` (including Switch 2026.18.0) reuse cached matchmaker tokens instead of re-requesting `/api/user` on every call. |
| `GET /api/filters` | `FiltersController.GetFilters` | Requires `Authorization: Bearer <token>`; returns permitted matchmaking filter keys (`{"filters":["Tags","NumImposters"]}`). |
| `GET /api/filtertags` | `FiltersController.GetFilterTags` | Accepts optional `lang` query parameter (e.g. `GameKeywords` uint32); returns `200 OK` with JSON string array `[]` so clients (such as `FilterTagManager.HandleRefreshedTags`) complete tag refresh without hitting 404. |
| `PUT /api/games`, `GET /api/games/{gameId}`, `POST /api/games`, `GET /api/games/filtered` | `GamesController` | Host server selection, room lookup by code, and filtered public room listings. |
