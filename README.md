# Family Hub



Self-hosted Family Operating System built with **Blazor Interactive Server** (.NET 10), **MongoDB Atlas**, **MudBlazor**, and **OpenAI**.



## Features



- Google OAuth login (whitelisted family accounts only)

- Shared family calendar with FullCalendar views

- AI assistant (chat) with tool calling for actions and queries

- Shopping list and weekly meal planner

- NHS rota import (APEX Excel format)

- Google Calendar sync for important events

- Encrypted family vault with PIN protection

- Background jobs (Quartz.NET): calendar sync, reminders, cleanup



## Quick Start



### Prerequisites



- [.NET 10 SDK](https://dotnet.microsoft.com/download)

- [MongoDB Atlas](https://www.mongodb.com/cloud/atlas) free cluster (M0)



### 1. Create MongoDB Atlas cluster



1. Sign up at [MongoDB Atlas](https://www.mongodb.com/cloud/atlas)

2. Create a free M0 cluster

3. Create a database user and allow your IP (or `0.0.0.0/0` for home server)

4. Copy the connection string (`mongodb+srv://...`)



### 2. Configure secrets



Copy `.env.example` to `.env` or set in `appsettings.Development.json`:



```json

{

  "MongoDB": {

    "ConnectionString": "mongodb+srv://user:pass@cluster.mongodb.net/?retryWrites=true&w=majority",

    "DatabaseName": "familyhub"

  }

}

```



Also set:



- `Auth:AllowedEmails` — your two Google accounts

- `Google:ClientId` / `Google:ClientSecret`

- `OpenAI:ApiKey`

- `Vault:EncryptionKey` — generate with `openssl rand -base64 32`



### 3. Run the app



```bash

dotnet run --project src/FamilyHub.Web

```



Open the URL shown in the terminal (e.g. https://localhost:5001).



Indexes and seed data are created automatically on first run.



## Google OAuth Setup



1. Create a project in Google Cloud Console

2. Enable Google Calendar API

3. Create OAuth 2.0 credentials (Web application)

4. Add authorized redirect URI: `https://localhost:<port>/signin-google`

5. Add both family emails to `Auth:AllowedEmails` in config



## Cloudflare Tunnel (Remote Access)



For access outside your home network without port forwarding:



```bash

cloudflared tunnel create familyhub

cloudflared tunnel route dns familyhub family.yourdomain.uk

```



Create `config.yml`:



```yaml

tunnel: <tunnel-id>

credentials-file: /path/to/credentials.json

ingress:

  - hostname: family.yourdomain.uk

    service: http://localhost:5000

  - service: http_status:404

```



Run: `cloudflared tunnel run familyhub`



## Project Structure



```

src/

  FamilyHub.Domain/         Entities and enums

  FamilyHub.Application/    Service interfaces, DTOs

  FamilyHub.Infrastructure/ MongoDB, AI, Google, Quartz

  FamilyHub.Web/            Blazor Server UI

tests/

  FamilyHub.Tests/

```



## NHS Rota Import



Upload APEX-style Excel rotas from **Settings** or via AI chat.



### APEX format (e.g. `APEX ROTA Sept 2025-Dec 2026.xlsx`)



The parser automatically:



1. Reads the year range from the filename (`2025`–`2026`)

2. Scans each sheet (skips combined/pattern sheets)

3. Finds **Binta** in column A (configurable via `Rota:StaffNameMatch`)

4. Reads dates from row 1 headers (`15-Sept`, `1-Oct`, …)

5. Maps cell values to shifts:

   - `7.5` hours → Long Day

   - `11.25` hours → Night

   - `0` → Off



Re-importing replaces existing shifts for the same date range.



## AI Assistant



The AI uses OpenAI with function calling. It never writes to the database directly — all actions go through application services:



- **Actions:** create events, manage shopping/meals, import rota

- **Queries:** calendar, shifts, free weekends, mutual free time, vault (PIN required)



Without an OpenAI API key, a limited offline fallback handles basic leave booking and shopping.



## Security



- Only whitelisted Google accounts can sign in

- Vault data encrypted at rest (AES-256-GCM)

- Vault requires PIN (never shown on dashboard)

- Secrets via environment variables only

- Use MongoDB Atlas IP allowlist in production



## License



Private family use.

