# Running an FDD team server

In local mode, every developer's agent starts its own `fdd-mcp` with its own SQLite file. In team mode, one
server holds the shared record for everyone: features, approvals, people, settings and connections. Each person's
agent talks to it over HTTP and signs in with a personal access token.

This guide is for the person who runs that server. Teammates only need [Joining a team server](#joining-a-team-server).

```
 developer's machine                          team server
 ┌───────────────────────┐   HTTPS            ┌───────────────────────────┐
 │ Claude Code           │   Bearer token     │ fdd-mcp serve (TLS)       │
 │  .mcp.json → /mcp     │───────────────────▶│  /mcp  /whoami  /health   │
 └───────────────────────┘                    │  outbox: sync, Slack      │
                                              │  database                 │
                                              └───────────────────────────┘
```

What lives only on the server:

| What | Where |
|---|---|
| The database | One SQLite file, or one SQL Server or PostgreSQL database, given with `--db-provider` and `--db`. It can hold several projects. |
| The encryption key | `FDD_ENCRYPTION_KEY`. It encrypts connection credentials (Azure DevOps, GitHub, Jira, Slack). |
| Connection secrets | Encrypted in the database and entered with `fdd connection` on the server. |
| Tokens | Only their SHA-256 hashes. A token is shown once, when it is created. |

Secrets never pass through an AI agent. People and connection secrets are added with the CLI, on the server.

## 1. Install

The server needs the .NET 10 runtime with ASP.NET Core, or the .NET 10 SDK.

Install both tools into a fixed folder rather than one user's profile, so a service account can run them:

```powershell
dotnet tool install Fdd.Toolkit.Server --tool-path C:\fdd\bin
dotnet tool install Fdd.Toolkit        --tool-path C:\fdd\bin
```

On Linux, use something like `--tool-path /opt/fdd/bin`. The examples below use Windows paths; the commands are
the same on Linux.

Pick a data folder that is not inside any repository, such as `C:\fdd\data` or `/var/lib/fdd`.

## 2. Create the encryption key

```powershell
C:\fdd\bin\fdd key
```

This prints a new key. Put it in the server's environment as `FDD_ENCRYPTION_KEY` (see step 5), and also keep a
copy in your password manager. Without the key, stored connection secrets cannot be read. If you replace the key,
every connection's secret has to be entered again with `fdd connection secret`.

You only need the key if you add connections. The server starts without it.

## 3. Set up the first project

Run this on the server, as yourself:

```powershell
C:\fdd\bin\fdd server init --db C:\fdd\data\fdd.db --project-name "Shop" --name "Your Name" --email you@example.com
```

This creates (or upgrades) the database, the project, you as its first admin, and the settings from the
`small-team` preset. Your roles are `project-owner`, `sysadmin` and `senior-developer` unless you pass `--roles`.
Pass `--preset company` for the stricter preset.

The command prints **your token once**. Copy it into your password manager now.

To host a second project on the same server, run `fdd server init` again with a different `--project-name`. A
token always belongs to one project, so the same person gets one token per project.

### Choose the database: SQLite, SQL Server or PostgreSQL

You choose the database with two settings, and every command in this guide takes both:

| Setting | Switch | Environment variable | Value |
|---|---|---|---|
| Provider | `--db-provider` | `FDD_DB_PROVIDER` | `sqlite` (the default), `sqlserver` or `postgres` |
| Database | `--db` | `FDD_DB` | a file path for SQLite, a connection string for the others |

The toolkit never guesses the provider from the text: a connection string without `--db-provider` is refused.
Where this guide shows `--db C:\fdd\data\fdd.db`, use your provider and connection string instead.

- **SQLite** (a file) needs nothing else. It suits a team of a few dozen people: a test with 20 people working at once
  had no errors and kept writes under half a second.
- **SQL Server** or **PostgreSQL** suit a company that already runs one, wants its backups and monitoring, or has many
  people. The server creates the database on its first start if its account may create databases. Otherwise ask your
  DBA for an empty database, and give the account full rights on it (`db_owner` on SQL Server; owner of the database
  on PostgreSQL).

```powershell
C:\fdd\bin\fdd server init --db-provider sqlserver --db "Server=sql01;Database=fdd;Trusted_Connection=True;TrustServerCertificate=True" --project-name "Shop"
C:\fdd\bin\fdd server init --db-provider postgres --db "Host=pg01;Database=fdd;Username=fdd" --project-name "Shop"
```

Keep passwords out of the connection string where you can: use Windows authentication on SQL Server
(`Trusted_Connection=True`), and a `.pgpass` file (`pgpass.conf` on Windows) for the service account on PostgreSQL.
If the connection string must hold a password, put it in `FDD_DB` in the service's environment rather than on the
command line, where other users of the machine can see it. The toolkit never prints a connection string.

## 4. Try it in a terminal

```powershell
C:\fdd\bin\fdd-mcp serve --db C:\fdd\data\fdd.db --urls http://localhost:5080
```

Then, from another terminal:

```powershell
curl.exe http://localhost:5080/health
curl.exe -H "Authorization: Bearer <your token>" http://localhost:5080/whoami
```

`/health` needs no token and answers `{"status":"ok",...}`. `/whoami` shows your name, project and roles; without
a valid token it answers 401.

The server applies database migrations every time it starts, so upgrading is: stop, update the tool, start (see
[Upgrading](#upgrading)).

Stop it with Ctrl+C, and set it up as a service.

## 5. Run it as a service

The server takes its settings from command-line switches or environment variables:

| Setting | Switch | Environment variable | Default |
|---|---|---|---|
| Database provider | `--db-provider` | `FDD_DB_PROVIDER` | `sqlite` |
| Database (SQLite file or connection string) | `--db` | `FDD_DB` | none (required) |
| Address to listen on | `--urls` | `ASPNETCORE_URLS` | `http://localhost:5080` |
| Encryption key | | `FDD_ENCRYPTION_KEY` | none |
| Log levels | | `Logging__LogLevel__Default` and similar | Information, with database and HTTP details at Warning |

Until HTTPS is on (step 6), keep the server on `http://localhost`, so that tokens do not travel over the network
unencrypted. If the server listens on plain HTTP where other computers can reach it, it writes a warning to its log
at every start.

### Windows

Create the service, give it its settings, and start it. The address and the certificate are set in step 6:

```powershell
sc.exe create fdd binPath= "C:\fdd\bin\fdd-mcp.exe serve --db C:\fdd\data\fdd.db" start= delayed-auto
reg add HKLM\SYSTEM\CurrentControlSet\Services\fdd /v Environment /t REG_MULTI_SZ /d "FDD_ENCRYPTION_KEY=<your key>" /f
sc.exe start fdd
```

The `Environment` value holds one `NAME=value` per line. To set several, separate them with `\0`, for example
`/d "FDD_ENCRYPTION_KEY=<key>\0ASPNETCORE_URLS=https://0.0.0.0:443"`.

The service runs as LocalSystem unless you change it. A dedicated account is better: give it modify rights on
`C:\fdd\data` and nothing else, then set it with `sc.exe config fdd obj= ".\fdd-svc" password= "..."`.

Warnings and errors go to the Windows Event Log, under Application. To see everything else too, run the same
`fdd-mcp serve ...` line in a terminal.

### Linux (systemd)

```ini
# /etc/systemd/system/fdd.service
[Unit]
Description=FDD team server
After=network.target

[Service]
Type=notify
User=fdd
ExecStart=/opt/fdd/bin/fdd-mcp serve --db /var/lib/fdd/fdd.db
EnvironmentFile=/etc/fdd/fdd.env
# Lets the server listen on port 443 without running as root.
AmbientCapabilities=CAP_NET_BIND_SERVICE
Restart=on-failure

[Install]
WantedBy=multi-user.target
```

```bash
sudo useradd --system --home /var/lib/fdd fdd
sudo install -d -o fdd -g fdd -m 700 /var/lib/fdd
echo 'FDD_ENCRYPTION_KEY=<your key>' | sudo tee /etc/fdd/fdd.env && sudo chmod 600 /etc/fdd/fdd.env
sudo systemctl daemon-reload && sudo systemctl enable --now fdd
journalctl -u fdd -f
```

### Limits

The server limits each person's requests, so one agent in a loop cannot slow everyone else down, and it refuses very
large requests. When a person goes over the limit, their agent gets `429 Too Many Requests` with a `Retry-After`
header; other people are not affected. Requests without a valid token are refused before they count.

| Setting (appsettings.json) | Environment variable | Default | Meaning |
|---|---|---|---|
| `Fdd:Limits:RequestsPerMinute` | `Fdd__Limits__RequestsPerMinute` | `600` | Requests per person per minute (10 a second). `0` turns the limit off. |
| `Fdd:Limits:MaxRequestKilobytes` | `Fdd__Limits__MaxRequestKilobytes` | `4096` | The largest request, in KB. A large feature document is about 100 KB. |

The defaults suit agents at normal work. Raise the request limit only if the server log shows people hitting it
during real work.

## 6. Turn on HTTPS

Every request carries a token in its `Authorization` header. Over plain HTTP anyone on the network can read it, so
other computers must reach the server only over HTTPS. The server serves HTTPS itself; no proxy is needed.

1. **Get a certificate** for the name people will use, for example `fdd.example.com`:
   - from your company's certificate authority (the usual choice inside a company: every company computer already
     trusts it), or
   - from a public authority such as Let's Encrypt (with win-acme on Windows, or certbot on Linux).

   You need the certificate with its private key: one `.pfx` file, or a `.crt` and a `.key` file. A self-signed
   certificate is only for a test: no one's computer trusts it, so `fdd join` and the agents refuse it.

2. **Give the server the address and the certificate**, in the service's environment (step 5):

   | Environment variable | Value |
   |---|---|
   | `ASPNETCORE_URLS` | `https://0.0.0.0:443` (or another port, such as `https://0.0.0.0:8443`) |
   | `Kestrel__Certificates__Default__Path` | The `.pfx` file, or the `.crt` file |
   | `Kestrel__Certificates__Default__Password` | The `.pfx` file's password |
   | `Kestrel__Certificates__Default__KeyPath` | The `.key` file, when the certificate is a `.crt` |

   On Windows, for example:

   ```powershell
   reg add HKLM\SYSTEM\CurrentControlSet\Services\fdd /v Environment /t REG_MULTI_SZ /f /d "FDD_ENCRYPTION_KEY=<your key>\0ASPNETCORE_URLS=https://0.0.0.0:443\0Kestrel__Certificates__Default__Path=C:\fdd\certs\fdd.pfx\0Kestrel__Certificates__Default__Password=<pfx password>"
   ```

   Only the service account and admins may read the certificate file and the settings, because they hold the key.

3. **Restart the service.** Its log shows `fdd team server listening on https://...`. If it shows
   `Plain HTTP on ...: tokens travel unencrypted`, HTTPS is not on yet: check the settings above.

4. **Open the firewall** for the HTTPS port only.

5. **Check it** from your own computer: `curl https://fdd.example.com/health`, then `fdd join --url
   https://fdd.example.com` in a repository.

When the certificate is renewed, replace the file and restart the service: the server reads the certificate when
it starts.

### With a reverse proxy (optional)

If your company already puts services behind a reverse proxy, the server can stay on `http://localhost:5080` behind
it. Two rules matter for MCP:

- **Don't buffer responses.** MCP can answer with a stream of server-sent events.
- **Pass the `Authorization` header through unchanged.**

**Caddy** gets a certificate by itself:

```
fdd.example.com {
    reverse_proxy localhost:5080 {
        flush_interval -1
    }
}
```

**nginx**:

```nginx
server {
    listen 443 ssl;
    server_name fdd.example.com;
    ssl_certificate     /etc/ssl/fdd.example.com.crt;
    ssl_certificate_key /etc/ssl/fdd.example.com.key;

    location / {
        proxy_pass http://localhost:5080;
        proxy_http_version 1.1;
        proxy_buffering off;
        proxy_read_timeout 300s;
    }
}
```

**IIS** works too, with the URL Rewrite and Application Request Routing modules set up as a reverse proxy to
`http://localhost:5080`. Turn off response buffering in ARR (set the response buffer threshold to 0).

Behind a proxy, port 5080 must not be reachable from other computers.

## 7. Add your team

For each teammate:

1. **Add them to the project.** Ask your agent, connected to the team server, to add them. It uses the `add_person`
   tool with their name, email and roles. Or ask the agent to "add Bea as developer and stakeholder".
2. **Make their token,** on the server:

   ```powershell
   C:\fdd\bin\fdd token create --db C:\fdd\data\fdd.db --email bea@example.com --name laptop --expires-days 180
   ```

3. **Send the token privately**, for example through your password manager's sharing or a direct message that
   expires. Don't use email or a team channel. The server cannot show the token again; if it is lost, make a new
   one and revoke the old one.

If the database holds several projects, add `--project "<name>"` to every `fdd token` command.

People are shared across the projects on one server: one person per email. Adding someone whose email another project
already knows links that same person, with the name they already have. Each project gives them their own roles,
tokens, notification address (for example their member id in that project's Slack) and core-feature notices. Once
someone is in more than one project, only they can change their name and email, because the other projects see
those too. An admin of one project can still set that person's address and notices for their own project.

## Joining a team server

Everyone, the admin included, does this once per machine and repository.

1. **Save your token as `FDD_TOKEN`** for your user account, then open a new terminal:

   ```powershell
   [Environment]::SetEnvironmentVariable("FDD_TOKEN", "<your token>", "User")
   ```

   On macOS or Linux, add `export FDD_TOKEN=<your token>` to your shell profile.

2. **Join from the repository's folder:**

   ```powershell
   fdd join --url https://fdd.example.com
   ```

   `fdd join` checks your token with the server and shows who you are. It then writes the `fdd` entry in
   `.mcp.json` and installs the skill files.

3. **Restart Claude Code** in the folder and approve the `fdd` server when asked.

`.mcp.json` contains `"Authorization": "Bearer ${FDD_TOKEN}"`, a reference to your environment variable, never the
token itself. **Commit it**, with the skill files under `.claude/skills/`. A teammate who clones the repository then
only needs to set their own `FDD_TOKEN`. Running `fdd join` anyway is a good check that the token works.

## Connections (Azure DevOps, GitHub, Jira, Slack)

Connections live on the server, so they are added there, with the server's database and your email:

```powershell
$env:FDD_ENCRYPTION_KEY = "<the server's key>"
C:\fdd\bin\fdd connection add --db C:\fdd\data\fdd.db --email you@example.com --name ado --type azure-devops --url https://dev.azure.com/your-org
```

The secret is asked for at a hidden prompt. The CLI must use **the same key as the service**, or the service won't
be able to read what you stored. Then ask your agent to set the sync mapping or notification rules, as the
`external-system` and `notifications` skills describe.

The server's outbox sends changes to Azure DevOps, GitHub, Jira and Slack when it starts, every two minutes, and when it stops.

## Attachments (screenshots, mockups, logs)

Attached files are kept out of the database, in a folder the whole team can reach, usually a network share. The
server only decides each file's path and keeps the record. Each person's agent copies the file there itself, because
the server cannot read files on anyone's laptop.

1. Create a share that every teammate can write to, e.g. `\\fileserver\fdd`, and give the service account read
   access if you want `list_attachments` to confirm files exist (`onDisk`). Without that, it shows `null`.
2. Register it on the server. A share with no credentials needs no encryption key:

   ```powershell
   C:\fdd\bin\fdd connection add --db C:\fdd\data\fdd.db --email you@example.com --name attachments --type file-share --url \\fileserver\fdd --auth none
   ```

Each work item gets its own folder, named by its ref (`FDD-1a2b3c4d`). Back the share up together with the
database: a record without its file only has its description left.

## Managing tokens

```powershell
C:\fdd\bin\fdd token list   --db C:\fdd\data\fdd.db
C:\fdd\bin\fdd token revoke --db C:\fdd\data\fdd.db --id <token id from the list>
```

`token list` shows each token's owner, name, first characters, state and when it was last used. Revoking takes
effect on the very next request.

A token also stops working when:

- it expires (`--expires-days`), or
- its owner no longer holds any role in the project. Removing someone's roles locks them out without touching
  their tokens.

When someone leaves, remove their roles, revoke their tokens, and reassign their open work.

## Backups

Everything the team has recorded is in the one database. On SQL Server or PostgreSQL, back it up like any other
database, with your usual backups. For SQLite, back the file up while the server runs with SQLite's own backup, which is
safe while writes are happening:

```bash
sqlite3 /var/lib/fdd/fdd.db ".backup '/backups/fdd-$(date +%F).db'"
```

Or use `fdd backup`, which does the same without sqlite3 and writes to a `backups` folder next to the database (or
`--out <file>`):

```powershell
C:\fdd\bin\fdd backup --db C:\fdd\data\fdd.db --out D:\backups\fdd-2026-12-01.db
```

When the server upgrades the database at start, it first copies a SQLite file to that `backups` folder and keeps the
last 5 of these copies.

Copying the file while the server is running is not safe: you may copy it half-written. If you copy files rather
than use `.backup`, stop the service first, and copy `fdd.db` together with any `fdd.db-wal` and `fdd.db-shm` next
to it.

Store the encryption key separately from the backups. A backup is useless for connections without the key, and the
two together give access to your external systems.

To restore: stop the service, put the backup in place as `fdd.db`, delete any `fdd.db-wal` and `fdd.db-shm` next to
it, and start the service.

## Upgrading

1. Back up the database.
2. Stop the service.
3. Update the tools:

   ```powershell
   dotnet tool update Fdd.Toolkit.Server --tool-path C:\fdd\bin
   dotnet tool update Fdd.Toolkit        --tool-path C:\fdd\bin
   ```

4. Start the service. It applies any new database migrations as it starts. Check `/health` for the new version.

Then one person installs the same version of the `fdd` CLI, runs `fdd update` in the repository, and commits the
result: the skill files, `.fdd-templates.json`, and `.mcp.json`, which now sends the new version to the server
(`X-Fdd-Version`). A skill someone changed is kept, with the new version next to it as `SKILL.md.new` to merge.
Teammates get the new skills with their next pull. Their agents always use the server's tools, so the tools need no
update on their machines. `CHANGELOG.md` lists what changed in each version.

The server refuses a project whose `.mcp.json` names another major.minor version, with a message that says how to fix
it. Thus a teammate with old skills sees the problem at once, and does not call tools that changed.

## Downgrading

Only the newer toolkit knows its migrations, so the database goes back first:

1. Back up the database, and stop the service.
2. With the newer `fdd` CLI, see what the downgrade undoes and which data it deletes:

   ```powershell
   fdd downgrade --to 0.16.0 --db-provider sqlserver --db "<connection string>"
   ```

3. Run it again with `--yes`.
4. Install the older tools with `dotnet tool update ... --version <older> --allow-downgrade`, and start the service.
5. One person runs `fdd update` with the older CLI in the repository and commits the result.

To go back to the backup instead, restore it with the database server's own tools (SQL Server, PostgreSQL), or with
`fdd restore --from <backup> --db <file> --yes` for SQLite. Changes made after the backup are lost.

## Security checklist

- [ ] The server is reachable only over HTTPS, and its log shows no `Plain HTTP on ...` warning.
- [ ] The certificate file and the service's settings can be read only by the service account and admins.
- [ ] The database folder can be read only by the service account and admins. It holds token hashes and
      encrypted connection secrets.
- [ ] `FDD_ENCRYPTION_KEY` is in the service's environment and in a password manager, and not in a repository or
      on the backup disk.
- [ ] Tokens are made with `--expires-days`, and sent privately.
- [ ] People who leave have their roles removed and their tokens revoked.
- [ ] Backups run and have been restored at least once as a test.

## Troubleshooting

| What you see | Why, and what to do |
|---|---|
| `fdd join`: "did not accept the token" | The token is mistyped, expired, revoked, or its owner holds no role in the project. Check with `fdd token list` on the server; make a new token. |
| `fdd join`: "Could not reach" | Wrong URL, the service is stopped, or a firewall is in the way. Try `curl https://<server>/health`. |
| Claude Code shows the fdd server as failed, though `fdd join` worked | Claude Code was started before `FDD_TOKEN` was set. Open a new terminal (or sign out and in on Windows), then restart Claude Code. |
| The log says `Plain HTTP on ...: tokens travel unencrypted` | HTTPS is not on. Set the address and the certificate (step 6), or listen on `http://localhost` only. |
| `fdd join` says the SSL connection could not be established | The computer does not trust the server's certificate: a self-signed one, or one from an authority the computer does not know. Use a certificate from your company's authority or a public one (step 6). |
| Tool calls hang or arrive all at once (with a reverse proxy) | The proxy is buffering. Turn buffering off (step 6, With a reverse proxy). |
| An agent gets `429 Too Many Requests` | That person went over `Fdd:Limits:RequestsPerMinute`. The agent waits for the time in `Retry-After`. If it happens in normal work, raise the limit (see Limits). |
| `413 Payload Too Large` | One request was larger than `Fdd:Limits:MaxRequestKilobytes`. Usually an agent sent a whole file where a summary was meant. |
| Connections fail with "cannot be decrypted" | The service and the CLI used different `FDD_ENCRYPTION_KEY` values, or the key was replaced. Set the right key, or enter the secret again with `fdd connection secret`. |
| `fdd token`: "holds several projects" | Add `--project "<name>"`. |
| The agent says "No attachments folder is set up" | Add the file-share connection (see [Attachments](#attachments-screenshots-mockups-logs)). |
| `list_attachments` shows `onDisk: null` | The server cannot see the share. That is fine; agents check the path themselves. Give the service account read access to see `true`/`false`. |
| The service won't start | Run the same `fdd-mcp serve ...` line in a terminal to see the error. Usually the `--db` path is missing or the folder isn't writable. |
