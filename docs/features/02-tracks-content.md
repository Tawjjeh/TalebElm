# Feature Specification: Tracks & Content Management

## 1. MVP Scope & Objective

Let a learner choose a software-learning Track, then study its Modules and Lessons in order. Track listing is live at `GET /api/tracks`. Enrollment and the nested Module/Lesson read endpoints are live.

## 2. Database & Domain Contract (Owned by DB/Domain Team)

### Entities & Fields

| Entity | Field | Type | Nullable | Constraints |
|---|---|---|---|---|
| Track | Id | `Guid` | No | PK, inherited from `BaseEntity` |
| Track | CreatedAt | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC |
| Track | Name | `string` | No | Initialized `string.Empty`; required, max length **150**, non-blank check |
| Track | Description | `string` | No | Initialized `string.Empty`; required, max length **1000**, non-blank check |
| Track | Status | `TrackStatus` | No | Enum: `Draft=0`, `Published=1`, `Archived=2`; new tracks must default to `Draft` |
| Module | Id | `Guid` | No | PK, inherited from `BaseEntity` |
| Module | CreatedAt | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC |
| Module | Title | `string` | No | Initialized `string.Empty`; required, max length **150**, non-blank check |
| Module | Summary | `string` | No | Initialized `string.Empty`; required, max length **500** |
| Module | Order | `int` | No | Position within Track (`>= 1`); `UNIQUE(TrackId, Order)` — no two Modules share an `Order` in one Track |
| Module | TrackId | `Guid` | No | FK → `Track.Id` with `DeleteBehavior.Restrict` |
| Lesson | Id | `Guid` | No | PK, inherited from `BaseEntity` |
| Lesson | CreatedAt | `DateTimeOffset` | No | Inherited from `BaseEntity`, UTC |
| Lesson | Title | `string` | No | Initialized `string.Empty`; required, max length **150**, non-blank check |
| Lesson | Content | `string` | No | Initialized `string.Empty`; required, free text (no max length) |
| Lesson | LessonType | `LessonType` | No | Enum: `Text=1`, `Video=2`, `Exercise=3`; new lessons must default to `Text` |
| Lesson | Order | `int` | No | Position within Module (`>= 1`); `UNIQUE(ModuleId, Order)` — no two Lessons share an `Order` in one Module |
| Lesson | ModuleId | `Guid` | No | FK → `Module.Id` with `DeleteBehavior.Restrict` |

### Enums

| Enum | Values |
|---|---|
| `TrackStatus` | `Draft = 0`, `Published = 1`, `Archived = 2` |
| `LessonType` | `Text = 1`, `Video = 2`, `Exercise = 3` |

> `LessonType` enum exists in code but `Lesson` entity does not yet have a `LessonType` property. Treat the field above as the intended MVP contract and keep implementation notes explicit until the entity is updated.

Lessons may cite books, official documentation, videos, or other references. The current `Lesson.Content` is the only lesson-material field; source links are specified separately in [Lessons & Learning Resources](03-lessons-and-learning-resources.md).

### Relationships

- `Track` → `Module`: one-to-many via `Module.TrackId` with `DeleteBehavior.Restrict` and navigation pair `Track.Modules` / `Module.Track`.
- `Module` → `Lesson`: one-to-many via `Lesson.ModuleId` with `DeleteBehavior.Restrict` and navigation pair `Module.Lessons` / `Lesson.Module`.
- `Module` → `Exam`: one-to-zero-or-one via `Exam.ModuleId` with `DeleteBehavior.Restrict` and `UNIQUE(ModuleId)`.

### Repository Interfaces

```csharp
public interface ITrackRepository : IRepository<Track> { }
public interface IModuleRepository : IRepository<Module> { }
public interface ILessonRepository : IRepository<Lesson> { }
```

### EF Core Notes

- `TrackConfiguration`, `ModuleConfiguration`, and `LessonConfiguration` map the relationships above through navigation properties with `DeleteBehavior.Restrict`.
- Enforce `UNIQUE(TrackId, Order)` (Modules), `UNIQUE(ModuleId, Order)` (Lessons), and `UNIQUE(ModuleId)` (Exams) as unique indexes.
- `AppDbContext` lives at `Infrastructure/Persistence/DbContext/AppDbContext.cs`; configurations at `Infrastructure/Persistence/Configurations/`; repository implementations at `Infrastructure/Persistence/Repositories/`.
- Ordering is applied by `ModuleRepository.GetByTrackIdAsync` for reads; ordering maintenance loads tracked siblings via `GetByTrackIdForUpdateAsync` / `GetByModuleIdForUpdateAsync` and shifts them with `SiblingOrdering`. Duplicate `Order` values are rejected by both Application validators and the unique indexes.

## 3. Application Contracts (Shared / Joint Ownership)

### DTOs

| DTO | Type | Fields |
|---|---|---|
| `CreateTrackRequest` | Input | `string Name`, `string Description` |
| `UpdateTrackRequest` | Input | `string Name`, `string Description` |
| `TrackResponse` | Output | `Guid Id`, `string Name`, `string Description`, `int Status` |
| `PagedTracksResponse` | Output | `IReadOnlyList<TrackResponse> Items`, `int Page`, `int PageSize`, `int TotalCount` |
| `CreateModuleRequest` | Input | `string Title`, `string Summary`, `int Order`, `Guid TrackId` |
| `UpdateModuleRequest` | Input | `string Title`, `string? Summary`, `int Order`, `Guid TrackId` |
| `ModuleResponse` | Output | `Guid Id`, `string Title`, `string Summary`, `int Order`, `Guid TrackId` |
| `CreateLessonRequest` | Input | `string Title`, `Guid ModuleId`, `int Order`, `string Content`, `LessonType Type` |
| `UpdateLessonRequest` | Input | `string Title`, `Guid ModuleId`, `int Order`, `string Content`, `LessonType Type` |
| `LessonResponse` | Output | `Guid Id`, `string Title`, `Guid ModuleId` |
| `LessonDetailResponse` | Output | Lesson fields plus ordered `LessonResourceResponse` items |

> Admin Track and Module authoring (`CreateAsync`, `UpdateAsync`, `DeleteAsync` on
> `ITrackService`/`IModuleService` with `AdminOnly` endpoints, route-authoritative
> ids, and `SiblingOrdering` compaction) is implemented. Admin Lesson authoring is
> implemented as well.

### Service Interfaces

`ITrackService`, `IModuleService`, and `ILessonService` live in `Application/Services/Abstraction/`:

```csharp
public interface ITrackService
{
    Task<IReadOnlyList<TrackResponse>> GetAllAsync();
    Task<TrackResponse> CreateAsync(CreateTrackRequest request);
    Task<PagedTracksResponse> GetPagedAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);
    Task<TrackDetailResponse> GetByIdAsync(Guid trackId, CancellationToken cancellationToken = default);
    Task<TrackResponse> UpdateAsync(Guid id, UpdateTrackRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task PublishAsync(Guid id, CancellationToken cancellationToken = default);
    Task ArchiveAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IModuleService
{
    Task<IReadOnlyList<ModuleResponse>> GetByTrackAsync(Guid trackId);
    Task<ModuleResponse> GetByIdAsync(Guid id);
    Task<ModuleResponse> CreateAsync(Guid trackId, CreateModuleRequest request, CancellationToken ct = default);
    Task<ModuleResponse> UpdateAsync(Guid id, UpdateModuleRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface ILessonService
{
    Task<IReadOnlyList<LessonResponse>> GetByModuleAsync(Guid moduleId);
    Task<LessonDetailResponse> GetByIdAsync(Guid id);
}
```

**Implementation status:** `TrackService.GetAllAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`, `GetPagedAsync`, `GetByIdAsync`, `PublishAsync`, and `ArchiveAsync`, `ModuleService.GetByTrackAsync`/`GetByIdAsync`/`CreateAsync`/`UpdateAsync`/`DeleteAsync`, and `LessonService.GetByModuleAsync`/`GetByIdAsync` are implemented. `TrackRepository` reads, `ModuleRepository` queries, and `LessonRepository` queries are implemented. Track, Module, and Lesson authoring routes are wired to controllers under the `AdminOnly` policy. The published/unlocked filters belong to the API/progression work.

### Field length and default status rules

- The max lengths in the entity table are enforced by `TrackConfiguration`,
  `ModuleConfiguration`, and `LessonConfiguration`. The Module/Lesson validators
  also check them; invoking those validators from HTTP is still target work.
- `TrackService.CreateAsync` creates every new Track with
  `Status = TrackStatus.Draft`; keep this default so a Track is never published
  accidentally. Publishing is a separate explicit operation.

### Track lifecycle rules

`TrackService.PublishAsync` and `ArchiveAsync` enforce these transitions:

| From | To | Guard |
|---|---|---|
| `Draft` | `Published` | The Track must contain at least one Module |
| `Published` | `Archived` | Always allowed; learner enrollments and progress are preserved |
| `Archived` | `Published` | Allowed, so an archived Track can be offered again |
| `Published` | `Published` | Rejected with `400` |
| `Archived` | `Archived` | Rejected with `400` |
| `Draft` | `Archived` | Rejected with `400`; a Track must be published before it can be archived |

A missing Track returns `404`. The routes are Admin-only and are the only way to
change a Track's status; no request body carries a status value.

### Update and delete behavior

- Track updates and deletes are implemented: `PUT /api/tracks/{trackId}` edits
  only `Draft` tracks (otherwise `400`) and `DELETE` rejects a Track that still
  has Modules, enrollments, or learner progress with `409 Conflict`. There is no
  cascade delete; archive first to preserve learner history.
- Module create/update/delete is implemented (#282). Create and update require
  the body `TrackId` to match the route/module track (`400` otherwise); a module
  cannot be moved to another track.
- Reject deleting a Module while it still has Lessons, an assigned Exam, or
  learner progress rows. Return `409 Conflict`.
- Updating a Module preserves unique ordering within its Track; changing `Order`
  shifts sibling Modules through `Application/Ordering/SiblingOrdering.cs`
  (`PrepareInsert`, `PrepareDelete`, `MoveAsync`).
- Deleting a Module re-sequences the remaining sibling Modules so their
  `Order` values stay contiguous (`1, 2, 3, ...`) and free of gaps, otherwise
  learner progress rows keyed to old orders become confusing. `SiblingOrdering.PrepareDelete` does the compaction after the #251 conflict guards.
- Deleting a Lesson is allowed only after confirming no downstream content linkage depends on it; re-sequence remaining Lessons in the Module after deletion (`SiblingOrdering.PrepareDelete`).
- Updating a Lesson can change title/content/type/order, but it must remain scoped to one Module unless a separate move operation is designed.
- When a Module or Lesson `Order` changes, shift siblings within the same parent
  in the same `UnitOfWork` transaction so no two siblings share an `Order`.
  `SiblingOrdering` implements this: insert/delete shifts run in one
  `SaveChangesAsync` (EF Core orders the updates so no transient duplicate
  `Order` exists), while a move runs as two saves inside one
  `IUnitOfWork.ExecuteInTransactionAsync` transaction — a single save cannot
  work because the mover and the intermediate range form a dependency cycle
  that EF Core refuses with a circular-dependency error. Callers load the
  siblings tracked via `IModuleRepository.GetByTrackIdForUpdateAsync` /
  `ILessonRepository.GetByModuleIdForUpdateAsync`; the read
  `GetByTrackIdAsync` / `GetByModuleIdAsync` return detached copies whose
  mutations would never be saved.

### Validators

- `CreateTrackRequestValidator` and `UpdateTrackRequestValidator` validate that `Name` and `Description` are not empty. Maximum-length rules are database-enforced for Track input today.
- `CreateModuleRequestValidator` / `UpdateModuleRequestValidator` enforce title, summary, order, and track id rules; the Module service invokes them for create and update.
- `CreateLessonRequestValidator` / `UpdateLessonRequestValidator` enforce title, module id, order, content, and type rules; the Lesson service invokes them for create and update.
- All validators are registered by `AddApplication()`.

## 4. API Endpoints Contract (Owned by API Team)

### Endpoints Table

| HTTP Method | Route | Request DTO | Response DTO | Status Codes |
|---|---|---|---|---|
| `GET` | `/api/tracks` | Query params: `page` (default 1), `pageSize` (default 20, max 100) | `PagedTracksResponse` | `200`, `400` |
| `POST` | `/api/tracks` | `CreateTrackRequest` | `TrackResponse` | Live (`AdminOnly`): `201`, `400`, `401`, `403` |
| `GET` | `/api/tracks/{id}` | — | `TrackDetailResponse` | Live (`StudentOnly`): `200`, `401`, `403`, `404` |
| `PATCH` | `/api/tracks/{trackId}/publish` | — | — | `200`, `400`, `401`, `403`, `404` |
| `PATCH` | `/api/tracks/{trackId}/archive` | — | — | `200`, `400`, `401`, `403`, `404` |
| `PUT` | `/api/tracks/{id}` | `UpdateTrackRequest` | `TrackResponse` | Live (`AdminOnly`): `200`, `400`, `401`, `403`, `404` |
| `DELETE` | `/api/tracks/{id}` | — | — | Live (`AdminOnly`): `204`, `401`, `403`, `404`, `409` |
| `GET` | `/api/tracks/{id}/modules` | — | `ModuleResponse[]` (planned) | Planned: `200`, `404` |
| `POST` | `/api/tracks/{trackId}/modules` | `CreateModuleRequest` | `ModuleResponse` | Live (`AdminOnly`): `201`, `400`, `401`, `403`, `404` |
| `GET` | `/api/modules/{id}` | — | (planned) | Planned: `200`, `404` |
| `PUT` | `/api/modules/{id}` | `UpdateModuleRequest` | `ModuleResponse` | Live (`AdminOnly`): `200`, `400`, `401`, `403`, `404` |
| `DELETE` | `/api/modules/{id}` | — | — | Live (`AdminOnly`): `204`, `401`, `403`, `404`, `409` |
| `GET` | `/api/modules/{moduleId}/lessons` | — | `LessonResponse[]` ordered | Live: `200`, `401`, `403`, `404` |
| `POST` | `/api/modules/{moduleId}/lessons` | `CreateLessonRequest` | `LessonDetailResponse` | Live (`AdminOnly`): `201`, `400`, `401`, `403`, `404` |
| `GET` | `/api/lessons/{lessonId}` | — | `LessonDetailResponse` with ordered resources | Live: `200`, `401`, `403`, `404` |
| `PUT` | `/api/lessons/{lessonId}` | `UpdateLessonRequest` | `LessonDetailResponse` | Live (`AdminOnly`): `200`, `400`, `401`, `403`, `404` |
| `DELETE` | `/api/lessons/{lessonId}` | — | — | Live (`AdminOnly`): `204`, `401`, `403`, `404` |

### Endpoint behavior notes

- `DELETE /api/tracks/{id}` fails with `409 Conflict` when the Track still has Modules or any learner enrollment/progress references.
- `DELETE /api/modules/{id}` fails with `409 Conflict` when Lessons, Exams, or learner progress depend on that Module.
- Track and Module write routes are live under `AdminOnly`; the route id is authoritative and a mismatched body `TrackId` returns `400`. Admin Lesson authoring routes are live as well.
- Learner-facing browse endpoints should return `404` for missing Track/Module/Lesson ids and `400` for invalid request payloads.
- `PATCH /api/tracks/{trackId}/publish` and `/archive` require the `AdminOnly` policy: anonymous callers get `401`, Students get `403`, and Admins reach the service. Both routes return `400` when the lifecycle transition is not allowed and `404` for an unknown Track. Track `PUT` is `Draft`-only, while Module writes are allowed on any Track status.

### Input Validation

- TrackService validates `CreateTrackRequest` and `UpdateTrackRequest` with FluentValidation; Name and Description must not be empty.
- Module and Lesson create/update validators are invoked by their services.
- The learner-facing Track browse/detail and nested Module/Lesson read routes are live; remaining Module read routes in the table are still planned.

## 5. Domain Exceptions

| Exception | When Thrown |
|---|---|
| `NotFoundException` | Track / Module / Lesson lookup by ID returns `null`, or the Track is not published |
| `UnauthorizedException` | The request carries no authenticated user id |
| `ForbiddenException` | The student is not enrolled in the Track or the Module is not unlocked |
| `ValidationException` | Missing required fields, duplicate `Order` values (planned), or a Track lifecycle transition that the rules above do not allow |
| `NotImplementedException` | Remaining placeholder controller actions and unimplemented use cases |

## Related external resources
Practice problems are configured per Module per Feature 07; external task verification is specified per Decision 35.
