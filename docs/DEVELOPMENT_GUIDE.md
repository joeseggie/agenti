# Development Guide - Agenti ERP

## Container Runtime Setup (Windows)

Use [Podman Desktop](https://podman-desktop.io/docs/intro) and its WSL 2 Podman
engine. Install the .NET 10 SDK separately. WSL 2 must already be enabled;
follow the [Windows prerequisites](https://podman-desktop.io/docs/installation/windows-install)
if it is not. Enabling virtualization may require administrator approval and a
restart; do not interrupt other WSL workloads.

Install Podman Desktop using its Windows installer (select **Only for me**), then
install the engine and a standalone Compose provider:

```powershell
winget install --id RedHat.Podman --exact --source winget
winget install --id Docker.DockerCompose --exact --source winget
```

Open a new PowerShell window after installation. Create the machine once:

```powershell
podman machine init --rootful --now
# On later sessions, start the existing machine if it is stopped:
podman machine start
podman info
```

Rootful refers only to the engine inside this dedicated VM. It supports the
Testcontainers resource reaper without disabling cleanup; the application image
still runs as the non-root `app` user. Do not switch an existing machine between
rootless and rootful to recover data: they have separate container/volume stores.

Select the independently installed Compose executable explicitly:

```powershell
$compose = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links\docker-compose.exe'
if (-not (Test-Path $compose)) { throw 'Install the standalone Compose package first.' }
$env:PODMAN_COMPOSE_PROVIDER = $compose
[Environment]::SetEnvironmentVariable('PODMAN_COMPOSE_PROVIDER', $compose, 'User')
podman compose version
```

The provider's executable/package name and the `DOCKER_*` settings below are
compatibility interfaces, not an additional container engine. Compose talks to
Podman; no other desktop runtime or `docker` CLI is required. Podman Desktop can
also [install a standalone Compose provider](https://podman-desktop.io/docs/compose/setting-up-compose).
If using that option, set `PODMAN_COMPOSE_PROVIDER` to its actual independent path.

Configure .NET Testcontainers in `%USERPROFILE%\.testcontainers.properties`
(merge these entries if the file already exists):

```properties
docker.host=npipe://./pipe/podman-machine-default
docker.socket.override=/run/podman/podman.sock
host.override=127.0.0.1
ryuk.disabled=false
```

For a differently named machine, obtain its pipe with
`podman machine inspect --format '{{.ConnectionInfo.PodmanPipe.Path}}'`.
Do **not** persist `DOCKER_HOST` on Windows: `podman compose` supplies its own
Go-compatible pipe URI, while .NET requires the two-slash URI above. Remove stale
`DOCKER_HOST`/`DOCKER_CONTEXT` environment overrides and conflicting
`TESTCONTAINERS_*` overrides; restart IDEs/terminals afterward. The existing
registry configuration must not select an uninstalled desktop credential helper.
Back it up before changing helper/context selectors; use `podman login` for any
private registries you still need.

GitHub-hosted test jobs configure Testcontainers for the Linux Podman API through
`.github/actions/setup-podman/action.yml`. Those ephemeral jobs use each
PostgreSQL container's Podman bridge IP because host-published ports are not
reachable from the runner, disable Ryuk because its handshake does not complete
reliably there, then explicitly remove test containers after each suite. This
CI-only workaround does not change the local Windows setup above, which keeps
Ryuk enabled.

### Preserving existing local data

Before replacing a container runtime, stop application writers, save a private
logical PostgreSQL cluster dump, then stop PostgreSQL cleanly and archive every
named/anonymous volume. Keep backups outside the repository with access limited
to your account. Import into **new, empty** Podman volumes and verify the source
and destination file contents before starting PostgreSQL. Cold-volume migration
requires the matching PostgreSQL major version/image and preserved ownership.
Do not delete the old runtime or backups until the app and restored data work.

`compose.yaml` uses the stable project name `agenti` and volume
`agenti_postgres_data`, independent of the checkout directory. This avoids
silently creating an empty database when switching worktrees. Only one checkout
can run this shared development container/port at a time; test databases use
separate disposable volumes and random ports. `podman compose down` preserves
the development volume; **`down -v` deletes it**.

## Quick Start

### 1. Start PostgreSQL Database
```powershell
cd C:\repos\Agenti
Copy-Item .env.example .env
# Set POSTGRES_PASSWORD in .env before starting the database.
podman compose up -d
```

Verify connection:
```bash
podman compose exec postgres psql -U agenti_user -d agenti_dev -c "SELECT 1"
```

The database binds only to `127.0.0.1:5432`. Adjust the user/database above if
you changed them in `.env`. The web app does not load Compose's `.env`: configure
the same credentials using user secrets (never commit them):

```powershell
dotnet user-secrets set 'ConnectionStrings:DefaultConnection' 'Host=127.0.0.1;Port=5432;Database=agenti_dev;Username=agenti_user;Password=<your-local-password>' --project EastSeat.Agenti.Web
dotnet user-secrets set 'Jwt:Key' '<a-random-secret-at-least-32-characters>' --project EastSeat.Agenti.Web
dotnet dev-certs https --trust
```

Replace placeholders privately. Do not overwrite an existing `.env` or
user-secrets configuration when working with a migrated database.

### 2. Build the Solution
```bash
cd C:\repos\Agenti
dotnet build
```

### 3. Apply Database Migrations
```bash
cd EastSeat.Agenti.Web
dotnet ef database update
```

### 4. Run the Application
```bash
dotnet run --launch-profile https
```

The app will be available at:
- **HTTPS**: `https://localhost:7060`
- **HTTP**: `http://localhost:5010`

## Project Navigation

- **Solution Root**: `C:\repos\Agenti\`
- **Main Project**: `C:\repos\Agenti\EastSeat.Agenti.Web\`
- **Features**: `C:\repos\Agenti\EastSeat.Agenti.Web\Features\`
- **Domain Entities**: `C:\repos\Agenti\EastSeat.Agenti.Web\Shared\Domain\Entities\`
- **DbContext**: `C:\repos\Agenti\EastSeat.Agenti.Web\Data\ApplicationDbContext.cs`

## Adding a New Feature Slice

### Template Structure

```
Features/YourFeature/
├── Models/
│   ├── YourFeatureRequest.cs         # Input DTO
│   ├── YourFeatureResponse.cs        # Output DTO
│   └── YourFeatureViewModel.cs       # Blazor component state
├── Components/
│   ├── YourFeatureForm.razor         # Main UI component
│   └── YourFeatureForm.razor.cs      # Code-behind
├── Services/
│   └── YourFeatureService.cs         # Business logic orchestration
├── Validators/
│   └── YourFeatureValidator.cs       # FluentValidation (if added)
└── Repositories/
    ├── IYourFeatureRepository.cs     # Data access interface
    └── YourFeatureRepository.cs      # EF Core implementation
```

### Steps

1. **Create the feature folder** under `Features/`
2. **Define domain logic** in Models
3. **Create a service** to orchestrate business logic
4. **Build the Blazor component** for UI
5. **Register in Program.cs** via dependency injection
6. **Add route** in Components/Pages or routing config

## Database Operations

### Add a Migration
```bash
cd EastSeat.Agenti.Web
dotnet ef migrations add MigrationName --output-dir Data/Migrations
dotnet ef database update
```

### View Current Schema
```bash
podman compose exec postgres psql -U agenti_user -d agenti_dev -c "\dt"
```

### Drop & Recreate Database
```bash
podman compose down -v
podman compose up -d
dotnet ef database update
```

## Blazor Server Components

### Basic Component Template

```razor
@page "/your-page"
@using EastSeat.Agenti.Web.Features.YourFeature.Models
@using EastSeat.Agenti.Web.Features.YourFeature
@inject YourFeatureService Service
@inject NavigationManager Nav

<MudContainer>
    <MudCard>
        <MudCardHeader>
            <MudText Typo="Typo.h5">Your Feature</MudText>
        </MudCardHeader>
        <MudCardContent>
            <EditForm Model="@Model" OnValidSubmit="@HandleSubmit">
                <DataAnnotationsValidator />
                <MudTextField @bind-Value="Model.Name" Label="Name" />
                <MudButton ButtonType="ButtonType.Submit" Variant="Variant.Filled" Color="Color.Primary">
                    Submit
                </MudButton>
            </EditForm>
        </MudCardContent>
    </MudCard>
</MudContainer>

@code {
    private YourFeatureRequest Model = new();

    private async Task HandleSubmit()
    {
        try
        {
            var response = await Service.CreateAsync(Model);
            Nav.NavigateTo("/success");
        }
        catch (Exception ex)
        {
            // Error handling
        }
    }
}
```

## DI Registration Pattern

In `Program.cs`:

```csharp
// Add your feature services
builder.Services.AddScoped<YourFeatureService>();
builder.Services.AddScoped<IYourFeatureRepository, YourFeatureRepository>();
```

## Important Class Namespaces

- **Domain Entities**: `EastSeat.Agenti.Shared.Domain.Entities`
- **Enums**: `EastSeat.Agenti.Shared.Domain.Enums`
- **DbContext**: `EastSeat.Agenti.Web.Data`
- **Feature Slices**: `EastSeat.Agenti.Web.Features.{FeatureName}`

## MudBlazor Components Usage

Common MudBlazor components already available:

```razor
<MudContainer>        <!-- Layout container -->
<MudCard>             <!-- Card component -->
<MudCardHeader>       <!-- Card header -->
<MudCardContent>      <!-- Card content -->
<MudButton>           <!-- Button -->
<MudTextField>        <!-- Text input -->
<MudDatePicker>       <!-- Date picker -->
<MudNumericField>     <!-- Number input -->
<MudSelect>           <!-- Dropdown -->
<MudTable>            <!-- Data table -->
<MudDialog>           <!-- Modal -->
<MudSnackbar>         <!-- Toast notifications -->
```

## Debugging

### Enable Entity Framework Logging
Add to `appsettings.json`:

```json
"Logging": {
  "LogLevel": {
    "Microsoft.EntityFrameworkCore": "Debug"
  }
}
```

### Debug Blazor Server
1. Use browser DevTools (F12)
2. Blazor debugging available via .NET debugging extension in VS Code
3. Server logs in terminal where `dotnet run` is executed

## Testing the Setup

1. **Check PostgreSQL is running**:
   ```bash
   podman ps --filter name=agenti-postgres
   ```

2. **Test database connection**:
   ```bash
   podman compose exec postgres pg_isready -U agenti_user -d agenti_dev
   ```

3. **Verify application build**:
   ```bash
   dotnet build
   ```

4. **Run application**:
   ```bash
   dotnet run
   ```

## Common Commands

| Task | Command |
|------|---------|
| Clean build | `dotnet clean && dotnet build` |
| Run tests | `dotnet test` |
| Create migration | `dotnet ef migrations add Name` |
| Update database | `dotnet ef database update` |
| View migrations | `dotnet ef migrations list` |
| Drop database | `dotnet ef database drop` |
| Stop containers | `podman compose down` |
| View logs | `podman compose logs -f postgres` |
| Build web image | `podman build --format docker -f EastSeat.Agenti.Web/Containerfile -t agenti .` |

The image format flag retains `HEALTHCHECK` metadata, which Podman's default OCI
format omits; it does not select a different container runtime. If a build stalls
on package downloads, check DNS on both Windows and the Podman machine. A
network-approved resolver can be supplied for that build with `--dns <resolver-ip>`
without changing the computer's or other WSL distributions' DNS configuration.

## Troubleshooting

### Bank reconciliation verification and rollout gate

The banking workflow separates closing submission (one provisional internal settlement)
from later administrator financial approval. Legacy sessions retain their original
rules. Statement intake is a Web Admin workflow that uses one shipped, versioned
universal CSV contract (`agenti-bank-statement-v2`); there is no per-bank parser
verification or sample-fixture gate, and Admins cannot upload or edit a schema. A
date-only CSV supports a transaction-date daily control and does not certify exact
session cutoffs. A synthetic JSON profile exists only in the test assemblies so the
browser journey can exercise the upload flow.

Accounts default to requiring bank-supplied running balances. Admins may explicitly
allow all-blank balances per account; such uploads require the same wallet's approved
opening count and retain computed-balance provenance. Mixed balances are rejected.
Fully supplied v1-format files remain compatible and retain bank-anchor checks.

Use the .NET 10 SDK. PostgreSQL integration and browser tests start their own
PostgreSQL 16 Testcontainers with generated credentials and random ports. They
never use `ConnectionStrings__DefaultConnection` for a development or production
database. Podman must be running with the API/reaper settings above; no shared
PostgreSQL service or test password secret is required in CI.

```powershell
dotnet test tests\EastSeat.Agenti.UnitTests\EastSeat.Agenti.UnitTests.csproj
dotnet test tests\EastSeat.Agenti.IntegrationTests\EastSeat.Agenti.IntegrationTests.csproj --filter "FullyQualifiedName~Reconciliation"
dotnet build tests\EastSeat.Agenti.E2ETests\EastSeat.Agenti.E2ETests.csproj
& .\tests\EastSeat.Agenti.E2ETests\bin\Debug\net10.0\playwright.ps1 install chromium
dotnet test tests\EastSeat.Agenti.E2ETests\EastSeat.Agenti.E2ETests.csproj --no-build --filter "Category!=AndroidDevice"
```

The browser journey captures a receipt, submits a locked closing, opens a later
session, uploads a synthetic statement for the statement date, matches it, and
approves the old closing without changing current balances.

The native journey exercises encrypted draft recovery after process termination,
receipt capture and the agent's closing submission. Statement upload and
reconciliation are Web Admin workflows and are not part of the Android app.
Create a **separate disposable AVD** whose name starts with
`agenti-reconciliation-`; never use a physical device or an existing personal AVD.
Start it, then use its exact emulator serial:

```powershell
dotnet build EastSeat.Agenti.Android\EastSeat.Agenti.Android.csproj -f net10.0-android -p:ApplicationId=com.eastseat.agenti.reconciliationtest -p:BankingTestApiUrl=https://127.0.0.1:58731/ -p:EmbedAssembliesIntoApk=true
$env:AGENTI_ANDROID_TEST_APK = (Resolve-Path EastSeat.Agenti.Android\bin\Debug\net10.0-android\com.eastseat.agenti.reconciliationtest-Signed.apk).Path
$env:AGENTI_ADB_PATH = '<Android SDK>\platform-tools\adb.exe'
$env:AGENTI_ANDROID_SERIAL = '<isolated emulator serial>'
# Optional for a dedicated ADB server: $env:AGENTI_ADB_SERVER_PORT = '5039'
dotnet test tests\EastSeat.Agenti.E2ETests\EastSeat.Agenti.E2ETests.csproj --filter "Category=AndroidDevice"
```

The test starts an isolated HTTPS backend on loopback port 58731 and a scoped
ADB reverse tunnel, installs only
the test application ID, and removes that application afterward. The backend
override is compiled into Debug builds only and rejects non-loopback hosts.
Native tests are explicitly skipped without the test APK setting. Rebuild the
normal application without these test properties before distribution.

Before production enrollment: confirm with Finance the bank balance basis
(ledger or available) and the source of the first opening baseline for each
account, approve evidence retention/access/backup arrangements, rehearse
migrations on a dedicated copy, and distribute the compatible Android client.
Pausing enrollment must not downgrade existing modern sessions or replay their
settlements.

### PostgreSQL Connection Issues
- Check the runtime: `podman machine list`, `podman info`
- Check if container is running: `podman ps`
- View logs: `podman compose logs postgres`
- Verify credentials in `.env` and private .NET user secrets
- Check `/health/ready` on the running app; a successful liveness response alone
  does not verify PostgreSQL connectivity

### EF Migration Issues
- Ensure project builds first: `dotnet build`
- Check connection string is correct
- Verify Npgsql package version matches .NET version

### Blazor Rendering Issues
- Check browser console (F12) for client errors
- Review terminal output for server errors
- Verify component is declared with correct `@page` directive

---

**Last Updated**: January 7, 2026
