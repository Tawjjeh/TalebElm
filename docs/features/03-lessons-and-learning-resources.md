# Feature Specification: Lessons & Learning Resources

## Status
`Lesson` exists with `Title`, `Content`, `Order`, `Type` (`LessonType`, default `Text`, guarded by `CK_Lessons_Type_Valid`), and `ModuleId`; its EF relationship to `Module` is configured with `Restrict`. `LessonResource` (with `UNIQUE(LessonId, Order)`), the shared `Resource` (`CK_Resources_UrlOrCitation_NotEmpty`), `LessonService` reads, `AdminOnly` lesson authoring (`POST /api/modules/{moduleId}/lessons`, `PUT|DELETE /api/lessons/{lessonId}`), and `AdminOnly` resource authoring (`ILessonResourceService` + `POST|PUT|DELETE /api/lessons/{lessonId}/resources[/{resourceId}]`) are implemented.

## MVP Objective
Let a learner study an authored explanation for each Lesson and open the books, official documentation, videos, or other sources selected by the content author. Keep lesson content and external resource links as separate data so a lesson can cite more than one source.

## Current Domain Contract

| Entity | Field | Type | Nullable | Constraints / Notes |
|---|---|---|---|---|
| Lesson | Id | Guid | No | Inherited primary key |
| Lesson | CreatedAt | DateTimeOffset | No | Inherited creation timestamp |
| Lesson | Title | string | No | Required, max length **150**, non-blank check |
| Lesson | Content | string | No | Required lesson explanation |
| Lesson | Order | int | No | Display order within a Module |
| Lesson | ModuleId | Guid | No | Parent Module identifier |
| Lesson | Type | LessonType | No | Lesson format; `Text = 1`, `Video = 2`, `Exercise = 3`; defaults to `Text`; `CHECK (Type IN (1, 2, 3))` |

### Relationship
- `Lesson.ModuleId` is a required FK to `Module.Id` with `DeleteBehavior.Restrict`; `Lesson.Module` is the navigation.
- A Lesson can have zero or more `LessonResource` rows. The relationship is uni-directional (`LessonResource.Lesson`, no `Lesson.Resources` collection).

## Current Resource Contract

`LessonResource` exists as a separate entity rather than packing external links into `Lesson.Content`:

| Entity | Field | Type | Nullable | Constraints / Notes |
|---|---|---|---|---|
| LessonResource | Id | Guid | No | Inherited primary key |
| LessonResource | LessonId | Guid | No | Required FK to Lesson |
| LessonResource | ResourceId | Guid | No | Required FK to the shared `Resource` |
| LessonResource | Note | string | Yes | Optional lesson-specific guidance, max 300 |
| LessonResource | Order | int | No | Display order within the Lesson |

Title, kind, URL, and citation live on the shared `Resource`. Keep `LessonType` separate from the resource kind: the former describes lesson format and is stored on Lesson (Decision 13); the latter describes a cited source. `Resource` stores `ResourceKind`; `LessonResourceResponse` maps it back to the existing `LessonResourceKind` contract, so `Course` and `Other` both surface as `Other`. `Lesson.Type` is implemented with a default of `Text` and rejects values outside 1–3 at the database level.

### Application Contract (Implemented)

- `LessonResourceResponse` carries `Id`, `Title`, `Kind`, `Url`, `Citation`, and `Order`, mapped from the joined `Resource`.
- `LessonDetailResponse` carries `Id`, `ModuleId`, `Title`, `Content`, `Order`, `Type`, and an ordered resource list.
- `ILessonService.GetByModuleAsync` returns ordered `LessonResponse` items; `GetByIdAsync` returns the detail with resources; `CreateAsync`, `UpdateAsync`, and `DeleteAsync` handle Admin lesson authoring with `SiblingOrdering` and `LessonResource` row removal on delete. `CreateLessonRequest` and `UpdateLessonRequest` carry `Title`, `ModuleId`, `Order`, `Content`, and `Type`.

### API Contract (Implemented)

| Method | Route | Purpose | Policy |
|---|---|---|---|
| GET | `/api/modules/{moduleId}/lessons` | List lessons in `Order` for an unlocked Module | `StudentOnly` |
| GET | `/api/lessons/{lessonId}` | Return lesson explanation and ordered resources | `StudentOnly` |
| POST | `/api/modules/{moduleId}/lessons` | Create a lesson and shift sibling orders atomically | `AdminOnly` |
| PUT | `/api/lessons/{lessonId}` | Update a lesson and shift sibling orders when `Order` changes | `AdminOnly` |
| DELETE | `/api/lessons/{lessonId}` | Delete a lesson, remove its `LessonResource` rows, and compact remaining orders | `AdminOnly` |
| POST | `/api/lessons/{lessonId}/resources` | Add a resource to a lesson and shift sibling orders atomically | `AdminOnly` |
| PUT | `/api/lessons/{lessonId}/resources/{resourceId}` | Update a lesson resource and reorder siblings when `Order` changes | `AdminOnly` |
| DELETE | `/api/lessons/{lessonId}/resources/{resourceId}` | Remove a resource link from a lesson and compact remaining orders | `AdminOnly` |

### Resource validation rules (proposed)

The database currently enforces required `Title` (max 200), optional `Citation` (max 500), and `Order > 0`. The remaining rules are target behavior:

- `Title` is required and has a max length of **200**.
- At least one of `Url` or `Citation` must be provided; both may be provided.
- When `Url` is present it must be a valid **absolute** URL using the `http` or
  `https` scheme. Reject relative paths, empty strings, and unsupported schemes
  with `ValidationException` (HTTP `400`).
- `Citation` is free text with a max length of **500** at the database boundary.
- `Order` must be a positive integer; ordering is re-sequenced within the Lesson
  on create/update/delete, mirroring the Module/Lesson ordering rule.

## Acceptance Criteria for the MVP Implementation

- A Lesson can contain authored text independently of its references.
- A Lesson can have zero or more resources, returned in `Order`.
- A resource has a readable title and either a valid URL or a citation.
- A URL resource is rejected with `400` when its URL is missing, relative, or not `http`/`https`.
- Deleting a Lesson removes its `LessonResource` links and keeps the shared `Resource` rows.
- Tests cover no resources, multiple ordered resources, URL resources, and citation-only resources.

## Shared Resource update (Target)
Lesson resources share a `Resource` entity per Decision 25, using a two-step non-destructive migration. See `docs/features/06-resource-hub.md` and `docs/features/10-automated-task-verification.md`.
