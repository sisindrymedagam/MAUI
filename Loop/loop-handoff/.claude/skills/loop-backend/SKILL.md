---
name: loop-backend
description: "Use when changing the Loop server (Loop.Web): login, tokens, roles, families, children, lessons, Loop videos, limits, sync, uploads, video conversion, the parent portal or self-hosting."
---

# Build the Loop server

Loop.Web is one ASP.NET Core app on .NET 10: API, parent portal and video worker, with EF Core on SQL Server. Families host it themselves for now.

## Before writing code

1. Read the controllers, entities and migrations you will touch.
2. If `docs/loop/backend-plan.md` exists, read the sections that apply. It overrides this skill.
3. The plan was written without seeing this code. Where they differ, report it and suggest which should change.
4. Never edit a migration that has already run. Add a new one.

## Rules that never bend

- Only parents have accounts. A child is a profile, never a login.
- Every family-owned row has a `FamilyId`. Check the family on every read and write, including file downloads. Return 404 for another family's item.
- No default password, in code or in a migration. The Owner is created on a setup page that works once.
- Signing keys and connection strings come from the environment, never the repository.
- Video files sit outside the public web folder and need sign-in.
- Never log passwords, tokens, PINs or children's names.
- Store little about a child: nickname, age group, limits, today's minutes, last lesson step. No birth date, photo, school or location. No behaviour tracking.

## Login

- Portal: cookie sign-in with a role check on every page. Roles are Owner and Parent.
- Phone: 30-minute access token and 90-day refresh token, one per device, stored hashed and changed on every use. Reuse of an old refresh token ends that device's session.
- Changing a password ends every session.
- After 5 wrong passwords, make each try wait longer, by account and by address. Give the same message for a wrong email and a wrong password.

## API

- New endpoints go under `/api/v1`. Keep `/account/token` and `/api/sync` working until no phone uses them.
- `GET /api/health` needs no sign-in and returns only the app name and version.
- Sync uses one rising change number, not time. Return up to 200 changes, `next` and `more`. Include deletions.
- Send only Ready videos, and lessons with 2 or 3 Ready steps that are switched on.
- A replaced video gets a higher `version`.
- Usage: each device sends its own total for a date, so repeats do no harm. The day follows the family's time zone.
- A higher limit starts tomorrow; a lower one starts today. The server's clock decides which change is latest.

## Uploads

1. Accept MP4 or MOV up to 200 MB in resumable pieces.
2. Check the real file type, not the name.
3. Convert with FFmpeg to H.264 and AAC MP4, at most 1080 x 1920 and 30 frames a second. Strip location and other metadata.
4. Refuse more than 3 minutes for Loop or 60 seconds for a lesson step.
5. Save under a random name, then mark it Ready. Convert one at a time in a background service that survives restarts.

Pass file paths to FFmpeg as separate arguments, never through a shell string.

## Portal

- Every page works in a phone browser, because parents film on phones.
- Starter lessons are read-only. Parents can hide or copy them.
- Use anti-forgery tokens on every form.

## Finish

1. Build, and run the tests. If you cannot, say so plainly.
2. For every new endpoint, add a test that another family gets 404 and a signed-out caller gets 401.
3. Try each migration on a copy of real data, and say what happens to existing users and shorts.
4. Update `docs/loop/backend-plan.md` if the design changed.
5. Report what changed, what was tested and what was not.
