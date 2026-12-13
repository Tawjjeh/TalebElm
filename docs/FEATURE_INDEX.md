# MVP Feature Index

This index separates current code from planned product behavior. A feature document must not be read as proof that its endpoints or business rules are already implemented.

| Document | Feature | Current state |
|---|---|---|
| [01-auth-identity.md](features/01-auth-identity.md) | User profiles and authentication | User fields (`PasswordHash`, `Role`), PBKDF2 password hashing, repositories, unique email index, JWT bearer validation, `StudentOnly`/`AdminOnly` policies, self/admin Users API routes (`/api/users/*`), and `POST /api/auth/register` + `POST /api/auth/login` (`IAuthService` + `IJwtTokenGenerator`), and login throttling per client IP and email are implemented |
| [02-tracks-content.md](features/02-tracks-content.md) | Tracks, Modules, and Lessons | Core entities, track creation and paging in `TrackService`, ordered Module/Lesson read services, and Admin Lesson authoring (`POST /api/modules/{moduleId}/lessons`, `PUT /api/lessons/{lessonId}`, `DELETE /api/lessons/{lessonId}` with `SiblingOrdering` compaction and `LessonResource` cleanup) exist; shared sibling ordering helpers (`SiblingOrdering`: insert/move/delete, `IUnitOfWork.ExecuteInTransactionAsync`) exist with SQLite tests for both Modules and Lessons; `GET /api/tracks`, `GET /api/tracks/{trackId}`, `POST /api/tracks/{trackId}/enrollment`, the nested `GET /api/modules/{moduleId}/lessons` and `GET /api/lessons/{lessonId}` reads, and the Admin-only `PATCH /api/tracks/{trackId}/publish` / `archive` lifecycle routes are live, the other delivery endpoints are placeholders |
| [03-lessons-and-learning-resources.md](features/03-lessons-and-learning-resources.md) | Lesson content and source links | Lesson text, the `LessonResource` join to the shared `Resource` (with `UNIQUE(LessonId, Order)` and `CK_Resources_UrlOrCitation_NotEmpty`), the lesson read endpoints, and Admin resource authoring (`POST/PUT/DELETE /api/lessons/{lessonId}/resources[/{resourceId}]`) are implemented |
| [04-exams-management.md](features/04-exams-management.md) | Exams, questions, and results | `Exam`, `ExamQuestion`, `ExamOption` entities, configurations, and server-side grading (`ExamService.SubmitAsync`, which also writes `Score` and `PassedExam` to `UserProgress`) exist; the learner exam API is wired (`GET /api/exams/{id}`, `POST /api/exams/{id}/submit`, `GET /api/modules/{moduleId}/exam`) with the learner-safe `ExamDetailResponse` (never `IsCorrect`) and a `403` lock check via `UserProgress.IsUnlocked`; a passing submit asks `ProgressionService` to unlock the next Module when both gates hold; admin create is implemented in the service (`ExamService.CreateAsync` with nested questions, validation, and 404/409); admin edit, controller wiring, and the problem-verified trigger for the gate are missing |
| [05-student-enrollment-and-progression.md](features/05-student-enrollment-and-progression.md) | Track enrollment and per-module progress | `UserProgress` persistence requires a matching `TrackEnrollment`, and `TrackEnrollmentService.EnrollAsync` creates the enrollment plus the first Module's unlocked progress; the enroll and progress endpoints are wired with `StudentOnly`, and progress reads return `404` for an unknown Track. The exam-side unlock is implemented through the shared dual gate (`ProgressionService.TryUnlockNextModuleAsync`), and the Admin manual unlock is implemented (`POST /api/progress/unlock`) and creates the enrollment when missing; the problem-side trigger is target |
| [06-resource-hub.md](features/06-resource-hub.md) | Public Resource Hub | `Technology` and `Resource` entities, EF Core configurations, migration, the `ITechnologyRepository` / `IResourceRepository` implementations, the public read service, and the link-health checker exist; admin services and endpoints are target |
| [07-module-problems-and-verification.md](features/07-module-problems-and-verification.md) | Practice problems and external verification | `ModuleProblem`, `UserExternalAccount`, `UserProblemCompletion` entities, their configurations/migrations, `IUserExternalAccountRepository`, the `ICodeforcesClient` contract and its Infrastructure implementation, and `ICodeforcesChallengeService` (challenge generation only) exist. A completion requires matching Module progress. Handle verification services, solve verification, and endpoints are target |
| [08-health-and-error-handling.md](features/08-health-and-error-handling.md) | Health endpoint and exception mapping | Health route and registered exception middleware exist, including `409 Conflict` and `503` external outage mapping; most feature controllers still return `501` |
| [09-capstone-project.md](features/09-capstone-project.md) | Capstone projects & track completion | `CapstoneProject` and `ProjectMilestone` persist with an enforced same-Track constraint for optional Module links. Milestone verification, derived completion, and endpoints are target |
| [10-automated-task-verification.md](features/10-automated-task-verification.md) | Automated GitHub task verification | `GitHubTask` and `TaskVersion` entities/repositories, Admin authoring endpoints (`/api/admin/tasks*`), `ModuleProblem.GitHubTaskId` constraint, `UserProblemCompletion`, GitHub OAuth account linking (`POST /api/users/me/external-accounts/github/start`, `GET /api/auth/github/callback`), the `IGitHubClient` contract, and its Infrastructure implementation exist; the SHA integrity service and learner verification endpoints are target |

## Other Documents

| Document | Purpose |
|---|---|
| [business/PRODUCT_VISION.md](business/PRODUCT_VISION.md) | Core product problem statement, personas, three pillars, risks, and success metrics |
| [business/ROADMAP.md](business/ROADMAP.md) | Phased delivery plan (Phases 0–5) with dependencies, scopes, and exit criteria |
| [business/SUSTAINABILITY.md](business/SUSTAINABILITY.md) | Proposed open-source sustainability options under GPL-3.0 |
| [TASK_TEMPLATE_SPEC.md](TASK_TEMPLATE_SPEC.md) | Official starter template repository structure, SHA extraction, and authoring specification |
| [MVP_LEARNING_JOURNEY.md](MVP_LEARNING_JOURNEY.md) | End-to-end learner flow, core rules, and current implementation gaps |
| [USER_STORIES.md](USER_STORIES.md) | Learner and content-admin stories with acceptance criteria |
| [OPEN_DECISIONS.md](OPEN_DECISIONS.md) | Product/technical decisions to settle before implementation |
| [API_ENDPOINTS.md](API_ENDPOINTS.md) | Current routes, target MVP routes, and who may call them |
| [DATABASE_ERD.md](DATABASE_ERD.md) | Current and proposed data model |
| [CLASS_FLOW.md](CLASS_FLOW.md) | Student flow and layer boundaries |
| [ARCHITECTURE.md](../ARCHITECTURE.md) | Technical conventions for contributors |
| [PROJECT_STRUCTURE.md](PROJECT_STRUCTURE.md) | Current source layout |
| [LOCAL_SETUP.md](LOCAL_SETUP.md) | Local database connection string and JWT signing key |
| [business/BUSINESS_RULES.md](business/BUSINESS_RULES.md) | Binding product rules with Implemented/Target status per rule |
| [business/WORKFLOWS.md](business/WORKFLOWS.md) | Business processes, state transitions, and failure map |
