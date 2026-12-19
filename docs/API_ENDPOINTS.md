# TalebElm API: Current Routes and MVP Target

This page separates routes currently declared in `TalebElm.Api` from the routes needed to complete the student learning journey. A controller class is not proof that its use case is implemented.

## 1. Routes Declared in the Current Code

| HTTP | Route | Current behavior |
|---|---|---|
| GET | `/api/health` | Returns `200 OK` with `healthy`. |
| POST | `/api/auth/register` | Anonymous; registers a new `Student` account (`RegisterRequestDTO`), trims/lowercases email, hashes password via PBKDF2, returns `201` with `AuthTokenResponse` (JWT access token + safe `UserResponse`), `400` on validation failure, or `409` on duplicate email. |
| POST | `/api/auth/login` | Anonymous; verifies credentials (`LoginRequestDTO`), returns `200` with `AuthTokenResponse`, `400` on invalid payload, or `401` identically for unknown email or wrong password. Endpoint-only rate limiting returns `429` with `Retry-After` after 5 attempts (default) per client IP and normalized email in a 60-second window; bodies above `LoginRateLimit:MaxBodyBytes` return `413`. Forwarded headers are honoured only for explicitly configured trusted proxies. |
| GET | `/api/users/me` | Authenticated; returns caller's own `UserProfileResponse` (`200`, `401`, `404`). |
| GET | `/api/users` | `AdminOnly`; returns paged `UserProfileResponse` items (`200`, `400`, `401`, `403`). |
| GET | `/api/users/{id}` | Own user or `AdminOnly`; returns `UserProfileResponse` (`200`, `401`, `403`, `404`). |
| POST | `/api/users` | `AdminOnly`; creates a user with PBKDF2-hashed password and role (`201`, `400`, `401`, `403`, `409`). |
| PUT | `/api/users/{id}` | `AdminOnly`; updates name, normalized email, and role (`200`, `400`, `401`, `403`, `404`, `409`). |
| DELETE | `/api/users/{id}` | `AdminOnly`; deletes a user when no enrollments or progress exist (`204`, `401`, `403`, `404`, `409`). |
| GET | `/api/tracks` | Returns paged published tracks (`PagedTracksResponse`) with `page` and `pageSize` query params; validates pagination rules. |
| GET | `/api/hub/technologies` | Public, anonymous; returns top-level categories. |
| GET | `/api/hub/technologies/{**slugPath}` | Public, anonymous; resolves nested technology paths and returns children plus approved resources. |
| GET | `/api/hub/topics/{id}/resources` | Public, anonymous; returns approved resources for a technology/topic, with paging and filters. |
| GET | `/api/hub/resources` | Public, anonymous; returns paged, filtered, approved resources. |
| POST | `/api/admin/hub/resources` | `AdminOnly`; creates a curated resource (`201`, `400`, `401`, `403`, `404`). |
| PUT | `/api/admin/hub/resources/{id}` | `AdminOnly`; updates a curated resource (`200`, `400`, `401`, `403`, `404`). |
| PUT | `/api/admin/hub/resources/{id}/status` | `AdminOnly`; updates resource moderation/health status (`200`, `400`, `401`, `403`, `404`). |
| DELETE | `/api/admin/hub/resources/{id}` | `AdminOnly`; deletes a resource (`204`, `401`, `403`, `404`, `409` if referenced by a lesson). |
| POST | `/api/admin/hub/technologies` | `AdminOnly`; creates a technology node (`201`, `400`, `401`, `403`, `404`, `409`). |
| PUT | `/api/admin/hub/technologies/{id}` | `AdminOnly`; updates a technology node (`200`, `400`, `401`, `403`, `404`, `409`). |
| DELETE | `/api/admin/hub/technologies/{id}` | `AdminOnly`; deletes a leaf technology (`204`, `401`, `403`, `404`, `409` if it has children). |
| GET | `/api/tracks/{trackId}` | Returns a published track with ordered modules (`TrackDetailResponse`); missing or unpublished tracks return `404`. Requires the `StudentOnly` policy. |
| POST | `/api/tracks/{trackId}/enrollment` | Enrolls the authenticated student (`StudentOnly` policy); returns `201` with `EnrollmentResponse` (`404` for a missing track, `409` for a duplicate enrollment). |
| POST | `/api/tracks` | Admin-only (`AdminOnly`); the action binds `CreateTrackRequest` and returns `401`/`403`, but `TrackService` create is not wired yet and it still throws domain `NotImplementedException` (`501`). |
| GET | `/api/modules/{moduleId}/lessons` | Returns the ordered lesson summaries of a Module in a published Track that the student has unlocked (`LessonResponse`); `404` for a missing Module or an unpublished Track, `403` when the Module is not unlocked. Requires the `StudentOnly` policy. |
| POST | `/api/modules/{moduleId}/lessons` | Admin-only (`AdminOnly`); creates a lesson (`CreateLessonRequest`) with `Lesson.Type` and atomically shifts sibling `Order` values (`SiblingOrdering.PrepareInsert`); returns `201` with `LessonDetailResponse`, `400` on validation/order errors, or `404` for a missing parent Module. |
| GET | `/api/lessons/{lessonId}` | Returns a lesson with its ordered resources (`LessonDetailResponse`); `404` for a missing lesson or one in an unpublished Track, `403` when the Module is not unlocked. Requires the `StudentOnly` policy. |
| PUT | `/api/lessons/{lessonId}` | Admin-only (`AdminOnly`); updates a lesson (`UpdateLessonRequest`), persisting `Lesson.Type` and shifting sibling `Order` values atomically when `Order` changes; returns `200` with `LessonDetailResponse`, `400` on invalid input/order/cross-module move, or `404` when missing. |
| DELETE | `/api/lessons/{lessonId}` | Admin-only (`AdminOnly`); deletes a lesson, removes its `LessonResource` rows, and compacts remaining sibling lessons' `Order` to `1..N` in one transaction; returns `204` or `404`. |
| GET | `/api/modules/{moduleId}/exam` | Returns the module's exam as a learner-safe `ExamDetailResponse` (no `IsCorrect`); `StudentOnly`, `403` when the module is locked for the learner, `404` when the module has no exam. |
| POST | `/api/lessons/{lessonId}/resources` | Admin-only (`AdminOnly`); adds a learning resource (`CreateLessonResourceRequest`, validated for absolute `http`/`https` URL and non-empty `Url` or `Citation`) and shifts sibling orders atomically; returns `201`, `400`, `401`, `403`, `404`. |
| PUT | `/api/lessons/{lessonId}/resources/{resourceId}` | Admin-only (`AdminOnly`); updates a lesson resource (`UpdateLessonResourceRequest`) and reorders siblings atomically when `Order` changes; returns `200`, `400`, `401`, `403`, `404`. |
| DELETE | `/api/lessons/{lessonId}/resources/{resourceId}` | Admin-only (`AdminOnly`); removes a resource link from a lesson and compacts remaining sibling orders to `1..N`; returns `204`, `401`, `403`, `404`. |
| GET | `/api/exams/{id}` | Returns the learner-safe `ExamDetailResponse` (no `IsCorrect`); `StudentOnly`, `403` when the module is locked for the learner, `404` when the exam is not found. |
| POST | `/api/exams` | Declared as a placeholder; throws domain `NotImplementedException`. (`ExamService.CreateAsync` is implemented with nested questions, validation, and 404/409 checks; controller wiring is a separate issue.) |
| POST | `/api/exams/{id}/submit` | Submits answers via `ExamService.SubmitAsync` (server-side grading, `StudentOnly`); the route id is authoritative over the body's `ExamId`. Returns `200` with `ExamResultResponse`, `403` when the module is locked, `404` when the exam is not found. |
| GET | `/api/progress/me` | Returns the authenticated Student's progress summaries via `IUserProgressService.GetMyProgressAsync` (`ProgressResponse` list); returns `200 OK`, `401`, and `403`. Requires the `StudentOnly` policy. |
| GET | `/api/progress/me/tracks/{trackId}` | Returns the student's progress for one Track via `IUserProgressService.GetByTrackAsync` (`ProgressResponse` list); returns `200 OK`, `401`, and `403`; `404 Not Found` for an unknown Track. Requires the `StudentOnly` policy. |
| POST | `/api/progress/unlock` | Admin-only manual module unlock (`AdminUnlockModuleRequest`); creates the progress row unlocked if missing, unlocks it in place if locked, no-op if already unlocked. Logs the audit event (admin, learner, module ids only). Returns `200` with `ProgressResponse`, `404` when the learner (as a Student) or module is not found. |
| GET | `/api/admin/tasks` | Admin-only (`AdminOnly`); returns all authored `GitHubTask` definitions (`GitHubTaskResponse`). |
| GET | `/api/admin/tasks/{taskId}` | Admin-only (`AdminOnly`); returns a `GitHubTask` definition with its `TaskVersion` releases (`GitHubTaskDetailResponse`); `404` when not found. |
| POST | `/api/admin/tasks` | Admin-only (`AdminOnly`); creates a `GitHubTask` definition (`CreateGitHubTaskRequest`); returns `201` with `GitHubTaskResponse` or `400` on validation errors. |
| PUT | `/api/admin/tasks/{taskId}` | Admin-only (`AdminOnly`); updates a `GitHubTask` definition (`UpdateGitHubTaskRequest`); returns `200` with `GitHubTaskResponse`, `400` on validation errors, or `404` when not found. |
| POST | `/api/admin/tasks/{taskId}/versions` | Admin-only (`AdminOnly`); creates a pinned `TaskVersion` release (`CreateTaskVersionRequest`) enforcing 40-char hex SHAs, unique `VersionTag`, and at most one `Active` version per task; returns `201`, `400`, `404`, or `409`. |
| PUT | `/api/admin/tasks/{taskId}/versions/{versionId}` | Admin-only (`AdminOnly`); updates a `TaskVersion` release including status transitions (`UpdateTaskVersionRequest`) while enforcing unique `VersionTag` and at most one `Active` version per task; returns `200`, `400`, `404`, or `409`. |
| GET | `/api/admin/modules/{moduleId}/problems` | Admin-only (`AdminOnly`); returns the Module's problems ordered by `Order` (`AdminModuleProblemResponse`); `404` when the Module is not found. |
| POST | `/api/admin/modules/{moduleId}/problems` | Admin-only (`AdminOnly`); creates a `ModuleProblem` (`ModuleProblemRequest`) enforcing title/identifier lengths, `Order >= 1`, the `Kind` rules, and an existing `GitHubTask` for `GitHubTask` problems (existence only, Decision 42); returns `201` with `AdminModuleProblemResponse`, `400`, `404` for a missing Module, or `409` when the `Order` is already used in the Module. |
| PUT | `/api/admin/problems/{problemId}` | Admin-only (`AdminOnly`); updates a `ModuleProblem` (`ModuleProblemRequest`) with the same rules; a problem never moves to another Module; returns `200` with `AdminModuleProblemResponse`, `400`, `404`, or `409` when the `Order` is already used. |
| DELETE | `/api/admin/problems/{problemId}` | Admin-only (`AdminOnly`); deletes a `ModuleProblem`; returns `204`, `404`, or `409` when learners have completed it (the restrictive foreign key becomes `ConflictException`). |
| POST | `/api/users/me/external-accounts/github/start` | Student-only (`StudentOnly`); returns `{ authorizeUrl }` containing a signed, single-use 10-minute OAuth `state` bound to the authenticated user (`GitHubOAuthStartResponse`); `401`, `404`, `409` if already linked, `503` if OAuth is not configured. |
| GET | `/api/auth/github/callback` | Anonymous; validates and consumes the single-use `state` (`400` if missing/tampered/expired/reused), exchanges `code` via `IGitHubOAuthClient`, persists `UserExternalAccount` (`Platform = GitHub`, `ExternalNumericId`, `Handle`, `Status = Verified`, `VerifiedAtUtc`), discards the access token immediately without logging or storing it, and redirects (`302`) to the configured frontend URL (`409` on conflict, `503` on GitHub outage). |

Authentication is configured in `Program.cs`; the `StudentOnly` and `AdminOnly` policies are registered, and controllers read the student id from the authenticated claims.

### OpenAPI in development

When the API runs with `ASPNETCORE_ENVIRONMENT=Development`, Swagger UI is served at `/swagger` and the generated document at `/swagger/v1/swagger.json`. The document is generated by Swashbuckle from the controllers and the Application DTOs, and it declares a JWT bearer security scheme for the future authentication contract. A route appearing in the document is still a placeholder until its controller, service wiring, and behavior tests are present. See [OPEN_DECISIONS](OPEN_DECISIONS.md) Decision 40.

## 2. Target MVP Student Journey

### Identity and Track selection

| HTTP | Route | Request | Response | Target status |
|---|---|---|---|---|
| POST | `/api/auth/register` | Registration request with name, email, password | User/profile response and auth result | 201, 400, 409 |
| POST | `/api/auth/login` | `LoginRequestDTO` | Token response | 200, 400, 401, 413, 429 |
| GET | `/api/tracks` | Query params: `page` (default 1), `pageSize` (default 20, max 100) | `PagedTracksResponse` with published Track summaries | 200, 400 |
| GET | `/api/tracks/{trackId}` | None | Track detail with ordered Modules | 200, 404 |
| POST | `/api/tracks/{trackId}/enrollment` | None; Student comes from auth | Enrollment response | 201, 401, 404, 409 |

Registration, login, JWT access-token issuance, and the `StudentOnly`/`AdminOnly` policies are wired in `AuthController` and `Program.cs`. `TrackEnrollment` persistence and enrollment endpoints are live.

### Lessons and learning sources

Both lesson read routes are live and documented in section 1: `GET /api/modules/{moduleId}/lessons` and `GET /api/lessons/{lessonId}`.

`Lesson` stores `Content`, `Order`, and `ModuleId`. `LessonResource` is now a join row (`LessonId`, `ResourceId`, `Order`, `Note`) to the shared `Resource`, which holds title, kind, URL, and citation. The lesson detail route loads the joined resources ordered and maps `ResourceKind` back to the existing `LessonResourceKind` response contract.

### Exams and progression

| HTTP | Route | Request | Response | Target status |
|---|---|---|---|---|
| GET | `/api/exams/{examId}` | None | Exam with Student-safe question/option DTOs | 200, 403, 404 |
| POST | `/api/exams/{examId}/submit` | Selected question/option IDs; Student from auth | Exam result and pass state | 200, 400, 401, 403, 404 |
| GET | `/api/progress/me` | None | Progress summaries for authenticated Student | 200, 401 |
| GET | `/api/progress/me/tracks/{trackId}` | None | Ordered progress for one Track | 200, 401, 404 |

`ExamService.SubmitAsync` grades `SubmitExamAnswersRequest` server-side from stored answer keys, updates `UserProgress` with latest `Score` and sticky `PassedExam`, and never exposes `IsCorrect`. Next-module unlock (`#208`) and `ExamsController` wiring (`#255`) are target.

### Practice problems & external verification

| HTTP | Route | Request | Response | Target status |
|---|---|---|---|---|
| GET | `/api/modules/{moduleId}/problems` | None | Ordered module problems list | 200, 401, 403, 404 |
| POST | `/api/users/me/external-accounts/codeforces` | Link request (handle) | Account details with challenge instructions | 201, 400, 401, 409 |
| POST | `/api/users/me/external-accounts/codeforces/verify` | None | Verified account details | 200, 400, 401, 404, 503 |
| POST | `/api/users/me/external-accounts/github/start` | None | `{ authorizeUrl }` with signed single-use 10-minute `state` | 200, 401, 404, 409, 503 |
| GET | `/api/auth/github/callback` | OAuth code & state | Redirect (`302`) to frontend after linking immutable numeric GitHub id | 302, 400, 409, 503 |
| POST | `/api/modules/{moduleId}/problems/verify` | None | Solves summary & module completion state | 200, 400, 401, 403, 429, 503 |
| POST | `/api/module-problems/{moduleProblemId}/verify` | Verify task request (repoName) | Task completion response & unlock state | 200, 400, 401, 403, 429, 503 |
| GET | `/api/admin/modules/{moduleId}/problems` | None | Ordered module problems (admin shape) | 200, 401, 403, 404 |
| POST | `/api/admin/modules/{moduleId}/problems` | Problem DTO | Created problem DTO | 201, 400, 401, 403, 404, 409 |
| PUT | `/api/admin/problems/{problemId}` | Problem DTO | Updated problem DTO | 200, 400, 401, 403, 404, 409 |
| DELETE | `/api/admin/problems/{problemId}` | None | None | 204, 401, 403, 404, 409 |
| POST | `/api/admin/tasks` | Task creation DTO | Created task DTO | 201, 400, 401, 403 |

### Public Resource Hub

| HTTP | Route | Request | Response | Target status |
|---|---|---|---|---|
| GET | `/api/hub/technologies` | None | Top-level languages & categories | 200 |
| GET | `/api/hub/technologies/{**slugPath}` | `search`, `language`, `level`, `isPaid`, `kind`, `page`, `size` | Technology detail with children and approved resources | 200, 400, 404 |
| GET | `/api/hub/topics/{id}/resources` | Same filters; `id` is a technology/topic GUID | Paged approved resources; `404` for an unknown topic | 200, 400, 404 |
| GET | `/api/hub/resources` | Same filters (all optional) | Paged approved resources; empty matches return `200` with an empty `Items` list | 200, 400 |
| POST | `/api/admin/hub/resources` | Resource creation DTO | Created resource DTO | 201, 400, 401, 403, 404 |
| PUT | `/api/admin/hub/resources/{id}` | Resource update DTO | Updated resource DTO | 200, 400, 401, 403, 404 |
| PUT | `/api/admin/hub/resources/{id}/status` | Resource status DTO | Updated resource DTO | 200, 400, 401, 403, 404 |
| DELETE | `/api/admin/hub/resources/{id}` | None | None | 204, 401, 403, 404, 409 |
| POST | `/api/admin/hub/technologies` | Technology creation DTO | Created technology DTO | 201, 400, 401, 403, 404, 409 |
| PUT | `/api/admin/hub/technologies/{id}` | Technology update DTO | Updated technology DTO | 200, 400, 401, 403, 404, 409 |
| DELETE | `/api/admin/hub/technologies/{id}` | None | None | 204, 401, 403, 404, 409 |

The four public Resource Hub GET routes and all seven `AdminOnly` Hub curation routes (`/api/admin/hub/*`) are implemented. `page` defaults to 1; `size` defaults to 20 (maximum 100). `page < 1` and `size` outside 1–100 return `400`. Only `Approved` resources are returned publicly.

### Capstone projects

| HTTP | Route | Request | Response | Target status |
|---|---|---|---|---|
| GET | `/api/tracks/{trackId}/project` | None | Capstone project & milestones | 200, 401, 403, 404 |
| GET | `/api/tracks/{trackId}/project/milestones` | None | Ordered milestones with completion status | 200, 401, 403, 404 |
| POST | `/api/tracks/{trackId}/project/milestones/{id}/verify` | Verify milestone request (repoName) | Milestone completion & track unlock state | 200, 400, 401, 403, 429, 503 |
| POST | `/api/admin/tracks/{trackId}/project` | Project creation DTO | Created capstone project DTO | 201, 400, 401, 403 |
| POST | `/api/admin/projects/{id}/milestones` | Project milestone creation DTO | Created milestone DTO | 201, 400, 401, 403 |

### Who may call (proposed)

The role model uses `UserRole` (`Student = 1`, `Instructor = 2`, `Admin = 3`). `Student` (the learner, default after registration) and `Admin` (content author/operator) are active in the MVP; `Instructor` is defined but reserved. "Learner" is an aggregate product term, not a stored role — see [`business/BUSINESS_RULES.md`](business/BUSINESS_RULES.md#role-taxonomy-decision-d-1).

| Access | Routes |
|---|---|
| Anonymous | `GET /api/health`, `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/hub/technologies*`, `GET /api/hub/topics/{id}/resources`, `GET /api/hub/resources` |
| Student (authenticated) | `GET /api/tracks`, `GET /api/tracks/{trackId}`, `POST /api/tracks/{trackId}/enrollment`, lesson reads, `GET /api/exams/{examId}`, `POST /api/exams/{examId}/submit`, `/api/progress/me*`, `GET /api/modules/{moduleId}/problems`, `/api/users/me/external-accounts*`, `POST /api/modules/{moduleId}/problems/verify`, `POST /api/module-problems/{moduleProblemId}/verify`, `/api/tracks/{trackId}/project*` |
| Admin | `POST/PUT/DELETE` on Tracks, Modules, Lessons, Exams, Hub resources, module problems, tasks, capstone projects/milestones, `POST /api/progress/unlock`, and `GET /api/users` |

Student-facing reads should also return a Track's Modules and Lessons only to an enrolled Student once the unlock rule is implemented: a locked Module's Lessons, Exam, and Problems must not be served. When an authenticated Student requests a Lesson, Exam, or Problem set that belongs to a Module the Student has not unlocked, the API must return `403 Forbidden` — not `404` — because the resource exists but the Student is not allowed to access it yet.

## 3. Validation and Response Rules

- Use GUID route identifiers and JSON DTOs.
- Return 400 for invalid input, 401 for missing/invalid authentication, 403 for forbidden actions, 404 for unknown resources, 409 for duplicate enrollment or exam-per-module conflicts, and 429 with `Retry-After` when a rate limit rejects a request.
- Keep controllers thin: bind HTTP input, call an Application service interface, and translate the result to HTTP. Do not put repository or progression logic in controllers.
- `ExceptionHandlingMiddleware` is registered and maps `NotFoundException` to 404. FluentValidation failures return `400` as a problem+json envelope with the existing `detail` plus an `errors` object keyed by camelCase property name (nested segments such as `lesson.title` are preserved). Domain `ValidationException` stays on its single-`detail` path. Unique and foreign-key violations from the database (a duplicate that raced past a pre-check, or a blocked dependent delete) become `ConflictException` in `UnitOfWork.SaveChangesAsync` and so return 409. Other database failures stay 500. See [08](features/08-health-and-error-handling.md).
- Do not document a planned route as implemented until its controller, service wiring, and behavior tests are present.

## 4. Out of Scope for the Core Learning Flow

Scheduling, attendance, and payments are not part of the current Track → Module → Lesson → Exam → Progress flow.

## Decisions 35 and 36 route updates
- Verification: `POST /api/module-problems/{moduleProblemId}/verify`.
- GitHub OAuth: `POST /api/users/me/external-accounts/github/start`, `GET /api/auth/github/callback`.
- Resource Hub admin: `POST /api/admin/hub/resources`, `PUT /api/admin/hub/resources/{id}`, `PUT /api/admin/hub/resources/{id}/status`, `DELETE /api/admin/hub/resources/{id}`.
- Hub public: `GET /api/hub/technologies/csharp/aspnet-core` style slug paths in addition to `GET /api/hub/topics/{id}/resources`.
