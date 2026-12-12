# Unconfirmed Users — Production Runbook

> Context: PR #2 (`security-audit-remediation`, merged in `ebfddc1`) set
> `options.SignIn.RequireConfirmedAccount = true` in `Server/Program.cs` and
> stopped auto-confirming public registrations in `Server/API/LoginController.cs`.
> Any pre-existing production user with `EmailConfirmed = 0/false` will be
> blocked from sign-in after deploy until confirmed. This runbook is read-only
> except for the explicitly marked manual-confirm statements.

## 1. Verified code paths (branch `main`, .NET 10)

| Flow | Endpoint | Auto-confirmed? | Evidence |
|---|---|---|---|
| Sign-in gate | `Server/Program.cs` | — | `options.SignIn.RequireConfirmedAccount = true;` (only occurrence in `Server/`) |
| Public registration, **first user** (bootstrap) | `POST /api/Login/Register` | **Yes** | `isFirstUser = userCount == 0`; if first user, `ConfirmEmailAsync(newUser, GenerateEmailConfirmationTokenAsync(newUser))`. Becomes Root Server Administrator. |
| Public registration, subsequent users | `POST /api/Login/Register` | **No** | Else branch calls `SendEmailConfirmationAsync(newUser)` only; user stays `EmailConfirmed = false` until they click the emailed link. Test asserts this: `Public registration must not auto-confirm`. |
| Confirm email (self-service) | `POST /api/Login/ConfirmEmail` and `GET /api/Login/ConfirmEmail` | Confirms on valid token | Decodes Base64Url token, `ConfirmEmailAsync(user, token)`; invalid/expired → `400 Invalid or expired confirmation token.` Frontend: `Zepwire.Web/src/components/ConfirmEmailView.tsx` → `api.confirmEmail()` in `src/lib/api.ts`. |
| Resend confirmation (self-service) | `POST /api/Login/ResendConfirmation` | Sends email if unconfirmed | Generic response always (no enumeration); rate-limited. |
| Admin confirm (manual) | `POST /api/Login/AdminConfirmEmail` | Confirms immediately | Server-admin only; idempotent; unknown user → 404 for admins. |
| Admin-created user | `POST /api/OrganizationManagement/RegisterUser` | **Yes** | After `CreateAsync`, unconditionally `ConfirmEmailAsync(newUser, GenerateEmailConfirmationTokenAsync(newUser))` (line ~198). |
| Org invite (new user) | `POST /api/OrganizationManagement/SendInvite` | **Yes** | Creates user via `_dataService.CreateUser(...)`, then `ConfirmEmailAsync(user, GenerateEmailConfirmationTokenAsync(user))` (line ~930) before sending invite email. Invitee still sets password via invite flow. |
| Admin password setup completion | `POST /api/Login/CompleteAdminPasswordSetup` | **Yes** | After successful `ResetPasswordAsync` with setup token: `user.EmailConfirmed = true;` then `UpdateAsync(user)`. |

**Summary:** First user, admin-created users, org-invite users, and users who
complete admin password setup are confirmed automatically. Only public
self-registrations (non-first) remain unconfirmed until the emailed
confirmation link is used. Pre-PR #2 public registrations were auto-confirmed
at creation time in the old flow, but any rows created while
`EmailConfirmed` was left false (or seeded/imported without confirmation)
are the lockout risk.

**Resend endpoint: exists (FU5, PR #5).** `POST /api/Login/ResendConfirmation`
(rate-limited) always returns the same generic success response — whether the
user exists, is already confirmed, or the email is blank — so it cannot be
used for account enumeration; the email is only sent when the user exists and
`EmailConfirmed` is false. **Admin confirm:** `POST /api/Login/AdminConfirmEmail`
(server-admin only, `IsServerAdmin || IsRootServerAdmin`) confirms a user
manually via a freshly generated token and is idempotent. Both are covered by
tests in `Tests/Server.Tests/LoginControllerTests.cs`.

## 2. Local DB check (2026-12-11, read-only)

`Server/Zepwire.db` opened read-only via a temporary `Microsoft.Data.Sqlite`
(10.0.16) dotnet script against table `ZepwireUsers`
(`builder.Entity<IdentityUser>().ToTable("ZepwireUsers")` in `Server/Data/AppDb.cs`):

- Total users: **0**
- `EmailConfirmed = 0`: **0**
- `EmailConfirmed <> 0`: **0**

The local DB is empty, so it proves nothing about production. **Run §3
against the production database before deploying.**

## 3. List unconfirmed users (run on production, read-only)

Table is `ZepwireUsers` for all providers (EF Core Identity store).
Mask emails in any ticket/log: show only first character of local part + domain,
e.g. `j***@example.com`. Prefer counts in shared reports; keep full emails in
the operator's private terminal only.

### SQLite

```sql
-- Count first
SELECT COUNT(*) AS total,
       SUM(CASE WHEN EmailConfirmed = 0 THEN 1 ELSE 0 END) AS unconfirmed
FROM ZepwireUsers;

-- List (mask before sharing)
SELECT Id, Email, UserName, EmailConfirmed FROM ZepwireUsers WHERE EmailConfirmed = 0;
```

### PostgreSQL

```sql
SELECT COUNT(*) AS total,
       COUNT(*) FILTER (WHERE NOT EmailConfirmed) AS unconfirmed
FROM "ZepwireUsers";

SELECT "Id", "Email", "UserName", "EmailConfirmed"
FROM "ZepwireUsers" WHERE NOT "EmailConfirmed";
```

### SQL Server

```sql
SELECT COUNT(*) AS total,
       SUM(CASE WHEN EmailConfirmed = 0 THEN 1 ELSE 0 END) AS unconfirmed
FROM ZepwireUsers;

SELECT Id, Email, UserName, EmailConfirmed FROM ZepwireUsers WHERE EmailConfirmed = 0;
```

## 4. Decision tree for an unconfirmed user

```
User cannot sign in ("account not confirmed" / sign-in rejected)
│
├─ Is the account legitimate (known person/org, expected email)?
│   ├─ NO / unknown → Do NOT confirm. Leave unconfirmed; consider deleting
│   │                 the account through normal admin user management.
│   └─ YES
│       ├─ Did they receive the confirmation email from registration?
│       │   ├─ YES → Ask them to click the link (lands on /confirm-email,
│       │   │        which POSTs /api/Login/ConfirmEmail). Done — no DB change.
│       │   └─ NO (lost/expired/spam-filtered)
│       │       → There is NO resend endpoint (see §6). Use manual SQL
│       │         UPDATE in §5 as last resort, after verifying identity
│       │         out-of-band (e.g. known admin vouches for the user).
│       └─ Alternative app flow: an admin can re-create/invite the user via
│          RegisterUser or SendInvite, both of which auto-confirm — but this
│          changes the account, so prefer the link or §5.
```

## 5. Manual confirmation (last resort — prefer the app flow)

> Warning: Directly setting `EmailConfirmed` bypasses proof of mailbox
> control. Only do this for a verified legitimate user who cannot receive
> the confirmation email. Back up the DB first, run in a transaction where
> supported, and confirm exactly one row is affected. Prefer the emailed
> `ConfirmEmail` link whenever possible.

SQLite:

```sql
UPDATE ZepwireUsers SET EmailConfirmed = 1 WHERE Email = '<user@example.com>';
```

PostgreSQL:

```sql
UPDATE "ZepwireUsers" SET "EmailConfirmed" = true WHERE "Email" = '<user@example.com>';
```

SQL Server:

```sql
UPDATE ZepwireUsers SET EmailConfirmed = 1 WHERE Email = '<user@example.com>';
```

Verify afterwards with the §3 list query (user should no longer appear).

## 6. Pre-deploy checklist (in order)

1. **Back up** the production database (provider-native backup/snapshot).
2. **Count** unconfirmed users with the §3 count query for your provider.
   Record only the count in the deploy ticket.
3. **List** unconfirmed users (§3); mask emails before pasting anywhere shared.
4. **Triage** each unconfirmed user per §4: legitimate → notify them to use
   the confirmation link *before* deploy (link works pre- and post-deploy);
   unknown/abandoned → leave unconfirmed (they stay locked out, which is the
   intended PR #2 behaviour) or delete via admin UI.
5. **Confirm the first/root admin** is confirmed (`EmailConfirmed = 1/true`).
   The bootstrap flow auto-confirms the first user, but verify — if the root
   admin is unconfirmed, confirm them via §5 before deploy or you may have
   no way to administer the server.
6. **Smoke-test sign-in** in staging with one confirmed and one unconfirmed
   test account; unconfirmed must be rejected, confirmed must succeed.
7. **Deploy**, then immediately test sign-in with a known confirmed account.
8. **Monitor** login failures for the first hour; if legitimate users report
   lockout, go to §7.

## 7. Rollback

If lockout occurs in production and triage cannot keep up:

- Revert the single line in `Server/Program.cs`:
  `options.SignIn.RequireConfirmedAccount = true;` → `false`
  (or revert PR #2's Program.cs hunk), rebuild, and redeploy.
- Effect: unconfirmed users can sign in again; `EmailConfirmed` flags remain
  truthful for later re-enablement.
- Re-enable only after §6 steps 2–5 show zero legitimate unconfirmed users,
  or after the §8 follow-ups ship.

## 8. Gaps / recommended code follow-ups (do NOT implement in this runbook)

1. **No resend-confirmation endpoint.** `SendEmailConfirmationAsync` is
   private and only called during `Register`. Add e.g.
   `POST /api/Login/ResendConfirmation` (rate-limited, no account
   enumeration: always return the same generic response) so lost/expired
   links are recoverable without raw SQL.
2. **No admin UI/API to confirm users.** `UserManagementView` cannot confirm
   or resend confirmation for a user. Add an admin action (server-admin
   only) to resend confirmation email, and optionally to confirm after
   out-of-band identity verification — audited in `SystemChangeLogs`.
3. **Stale comment in `LoginController.Register`** says sign-in enforcement
   depends on Program.cs "owned by another agent; until then unconfirmed
   users can still sign in" — now outdated since `RequireConfirmedAccount = true`
   is set. Update the comment when next touching the file.
4. **No expiry/cleanup policy** for never-confirmed accounts; consider a
   periodic job or admin report for stale unconfirmed registrations.
