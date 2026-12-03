# Local Setup

Two settings need attention on a fresh checkout: the database connection string
and the JWT signing key.

## Database connection string

### 1. The setting name

```text
ConnectionStrings:TalebElm
```

### 2. The default for local development

`src/TalebElm.Api/appsettings.Development.json` already contains:

```json
"ConnectionStrings": {
  "TalebElm": "Data Source=talebelm.db"
}
```

This creates a file called `talebelm.db` next to the running app. You do not
need to change anything to get started.

`appsettings.json` does **not** contain this setting on purpose. Outside of
`Development`, the connection string must be given by the environment.

### 3. Overriding it locally

If you want to use a different database file, set an environment variable.
It wins over the value in `appsettings.Development.json`.

**macOS / Linux:**

```bash
export ConnectionStrings__TalebElm="Data Source=my-other.db"
```

**Windows (PowerShell):**

```powershell
$env:ConnectionStrings__TalebElm="Data Source=my-other.db"
```

These environment variables only last until you end the terminal session.

### 4. "Connection string 'TalebElm' does not exist or is empty"

You will see this error if the setting is missing or blank. To fix it, either:

- run the app in the `Development` environment (the default when you run it
  locally), so `appsettings.Development.json` is used, or
- set the `ConnectionStrings__TalebElm` environment variable as shown above.

## JWT signing key

### 5. The setting name

```text
Jwt:Key
```

The key must be at least 32 characters (256 bits). The API validates it on
startup, so a missing or shorter key stops the host with an options validation
error instead of failing later during token signing.

`appsettings.json` does **not** contain a key on purpose. Production must supply
it through the environment:

```bash
export Jwt__Key="<at-least-32-characters>"
```

### 6. The default for local development

`src/TalebElm.Api/appsettings.Development.json` contains a throwaway key so the
API starts on a fresh checkout. It is a development placeholder, not a real
secret.

If you want your own key, use user secrets. The project id lives in
`src/TalebElm.Api/TalebElm.Api.csproj`.

```bash
dotnet user-secrets set "Jwt:Key" "<at-least-32-characters>" --project src/TalebElm.Api
```

User secrets take precedence over `appsettings.Development.json` and are never
committed.

## 7. Safety

- Database files (`*.db`, `*.db-shm`, `*.db-wal`) are ignored by git. Never
  commit them, they can contain real user data.
- Never put passwords, production connection strings, or a real JWT signing key
  in any committed `appsettings*.json` file. The key in
  `appsettings.Development.json` is a throwaway for local development only.
- Before every commit, run `git diff` and check your changes.
