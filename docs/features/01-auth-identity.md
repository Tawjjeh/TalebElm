# Feature Specification: Auth & User Identity

## 1. MVP Scope & Objective

Create a student account and identify the student on later requests. The `User` model, `UserRole`, password hashing (PBKDF2 via ASP.NET Core Identity), repository, and unique email index exist. Login and register request DTOs/validators, JWT bearer validation, the named authorization policies, and bounded login-endpoint throttling are wired in the API; credential validation, registration, login, and token issuance are not implemented.

## 2. Database & Domain Contract (Owned by DB/Domain Team)

### Entities & Fields

| Entity | Field | Type | Nullable | Constraints |
|---|---|---|---|---|
| User | Id | `Guid` | No | PK, inherited from `BaseEntity`, auto-generated |
| User | CreatedAt | `DateTimeOffset` | No | Inherited from `BaseEntity`, initialized to UTC |
| User | Name | `string` | No | Initialized to `string.Empty`; required, max 100, non-blank check |
| User | Email | `string` | No | Initialized to `string.Empty`; required, max 256, unique `NOCASE` index, non-blank check |
| User | PasswordHash | `string` | No | Required, non-blank check; PBKDF2 hash produced by `IPasswordHasher`, never a raw password |
| User | Role | `UserRole` | No | Defaults to `Student` (1); values `Student`/`Instructor`/`Admin` |
| User | JoinedAt | `DateTime` | No | No database default configured; registration sets server UTC (target) |

`CreatedAt` is the technical row-creation timestamp inherited from `BaseEntity`. `JoinedAt` is the business timestamp for when the student joined the platform; it may match `CreatedAt` for self-registration, but it remains a separate field so imports or backfilled accounts can preserve the actual join date.

`PasswordHash` is required and stores a PBKDF2 hash; a raw password must never be stored, logged, or returned. `Role` is the `UserRole` enum (`Student = 1`, `Instructor = 2`, `Admin = 3`).

### Relationships

- `User` has a `TrackEnrollments` collection; each `TrackEnrollment` has a required `User` FK with `Restrict` delete behavior.
- `UserProgress.UserId` has a required FK to `User.Id` with `Restrict` delete behavior, plus a `UserProgress.User` navigation.

### Repository Interface

```csharp
public interface IUserRepository : IRepository<User> { }
```

## 3. Application Contracts (Shared / Joint Ownership)

### DTOs

| DTO | Type | Fields |
|---|---|---|
| `CreateUserRequest` | Input | `string Name`, `string Email` |
| `LoginRequestDTO` | Input | `string Email`, `string Password` (exists; not yet bound by the endpoint) |
| `RegisterRequestDTO` | Input | `string Name`, `string Email`, `string Password` (exists; not yet bound by the endpoint) |
| `UserResponse` | Output | `Guid Id`, `string Name`, `string Email` |

> Login and register request DTOs and validators exist. A token-response DTO and an authentication service do not exist yet.

### Planned authentication contracts

- Wire the existing `RegisterRequestDTO` into the registration endpoint.
- Wire the existing `LoginRequestDTO` into the login endpoint; the email/password validator already exists.
- Add `AuthTokenResponse` with access token, expiry, and basic user identity metadata. No refresh token in the MVP (Decision 1).
- Add `IAuthService` to validate credentials, hash passwords, and issue/revoke tokens.

### Password policy (Decided, MVP)

Passwords are never stored or returned in plain text. Registration enforces the
following complexity rules before hashing (see [OPEN_DECISIONS.md](../OPEN_DECISIONS.md)):

| Rule | Requirement |
|---|---|
| Minimum length | 8 characters |
| Maximum length | 128 characters (protects hashing cost) |
| Character mix | At least one letter and at least one digit |
| Buffer | Reject leading/trailing whitespace-only passwords |
| Storage | Hash with a salted, slow algorithm (e.g. ASP.NET Core `PasswordHasher<T>`); never return the hash |

These values are Decided (MVP) in Decision 14; keep the validator and the hash parameters in sync.

### Role model and authorization policies

Three roles are defined in `UserRole`: `Student` (default after self-registration), `Instructor` (reserved, no distinct MVP permissions) and `Admin` (content author/operator). `Student` and `Admin` are active in the MVP. "Learner" is an aggregate product term, not a stored role — see [`business/BUSINESS_RULES.md`](../business/BUSINESS_RULES.md#role-taxonomy-decision-d-1). Roles are surfaced
as role claims in the issued token. Authorization is enforced with named
policies, not ad-hoc checks in controllers:

| Policy | Roles allowed | Applies to |
|---|---|---|
| `StudentOnly` | `Student`, `Admin` | `GET /api/tracks`, `GET /api/tracks/{id}`, enrollment, lesson reads, exams, `/api/progress/me*` |
| `AdminOnly` | `Admin` | `POST/PUT/DELETE` on Tracks, Modules, Lessons, Exams, and `GET /api/users` |

#### Admin Account Provisioning (MVP)
Self-registration (`POST /api/auth/register`) only creates accounts with the default `Student` role. The first `Admin` account cannot be self-registered via public endpoints; it is provisioned through database seeding or initial startup scripts (`DbInitializer`/manual database insert with a pre-hashed password).

Critical user-management operations (`PUT /api/users/{id}`,
`DELETE /api/users/{id}`) must be `AdminOnly`. A student may read and update
only their own profile; any attempt to modify another user must return `403`.

### Service Interface

```csharp
public interface IUserService
{
    Task<IReadOnlyList<UserResponse>> GetAllAsync();
    Task<UserResponse> CreateAsync(CreateUserRequest request);
}
```

**Implementation status:** `UserService` methods are placeholders. No authentication service interface or identity-provider integration exists; JWT bearer validation is registered in the API.

## 4. API Endpoints Contract (Owned by API Team)

### Endpoints Table

| HTTP Method | Route | Request DTO | Response DTO | Status Codes |
|---|---|---|---|---|
| `POST` | `/api/auth/login` | `LoginRequestDTO` (exists; not yet bound) | — (none declared) | Current action throws `NotImplementedException`; rate-limited per client IP and normalized email (`429` + `Retry-After`); oversized bodies return `413`; target `200`, `400`, `401`, `413`, `429` |
| `GET` | `/api/users` | — | `UserResponse[]` (planned) | Throws domain `NotImplementedException` |
| `GET` | `/api/users/{id}` | — | `UserResponse` (planned) | Planned: `200`, `404` |
| `POST` | `/api/users` | `CreateUserRequest` (exists) | `UserResponse` (planned) | Throws domain `NotImplementedException`; the action currently takes no body |
| `POST` | `/api/auth/register` | `RegisterRequestDTO` (exists; not yet bound) | `AuthTokenResponse` or `UserResponse` (planned) | Planned: `201`, `400`, `409` |
| `PUT` | `/api/users/{id}` | `UpdateUserRequest` (planned) | `UserResponse` (planned) | Planned: `200`, `400`, `403`, `404` |
| `DELETE` | `/api/users/{id}` | — | — | Planned: `204`, `403`, `404` |

### Authentication and authorization rules

- Password hashing is implemented through `IPasswordHasher`/`PasswordHasher`. Token validation is implemented with JWT bearer; credential validation and access-token issuance are still planned. The MVP needs login, access-token issuance, and token lifetime behavior. No refresh token in the MVP (Decision 1).
- `POST /api/auth/login` is protected by ASP.NET Core's built-in rate limiter, partitioned by client IP and normalized (trimmed, lowercase) email. The default limit is 5 attempts per 60-second window; rejected requests return `429 Too Many Requests` with `Retry-After`. The limit is endpoint-specific and configured under `LoginRateLimit`, which also caps the parsed request body (`MaxBodyBytes`, default 16 KiB) and email length (`MaxEmailLength`, default 256); oversized bodies return `413 Payload Too Large`. Malformed JSON is treated as an empty email partition rather than failing the request. Credential failures must remain indistinguishable (`401`) once login is implemented; the limiter must not add an account-existence signal.
- Forwarded headers are disabled by default. A deployment behind a reverse proxy must enable `TrustedProxies:Enabled` and list the proxy addresses or networks under `KnownProxies`/`KnownNetworks`; `X-Forwarded-For` is ignored unless the immediate peer is explicitly trusted. Configure `ForwardLimit` to the proxy-chain length. With forwarding disabled, the limiter uses the direct connection address.
- The built-in limiter state is per process. A multi-instance deployment needs sticky routing or a distributed limiter store; the current implementation does not share counters between API instances.
- `GET /api/users/{id}` is a separate read contract from list/create and should throw `NotFoundException` when the user does not exist.
- Critical user-management operations such as `PUT /api/users/{id}` and `DELETE /api/users/{id}` must be role-protected. A student should not update or delete arbitrary users.
- Enforcement uses the `StudentOnly` and `AdminOnly` policies defined above. Attribute-level `[Authorize(Policy = "...")]` is preferred over manual role checks so the rule lives in one place.
- The role model and JWT bearer validation are implemented; role claims are issued by the future login flow, and the named authorization policies are registered.

### Input Validation

- Login and register request validators exist, but the controllers do not bind or execute them yet.
- Email uniqueness and non-blank checks are implemented at the database boundary; the registration/login credential flow is not implemented.
- Passwords must satisfy the password policy above; the raw password must never be logged or returned.
- The `POST /api/users` action currently accepts no request parameter, even though `CreateUserRequest` exists.
- Password hashing and the default `Student` role are decided; token issuance remains. Keep credentials out of response DTOs.

## 5. Domain Exceptions

| Exception | When Thrown |
|---|---|
| `NotFoundException` | User lookup by ID returns `null` |
| `ValidationException` | Missing/invalid name, email, or password fields (planned) |
| `ConflictException` | Duplicate email on registration (planned; unique index already rejects it) |
| `NotImplementedException` | Remaining placeholder auth/user controller actions and service methods |

## Related external accounts and problems
External account lifecycle is specified under Decision 33 and Feature 07.
