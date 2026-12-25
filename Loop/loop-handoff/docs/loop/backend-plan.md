# Backend plan

Dec 25, 2026 · @Sisindry medagam

Keep the existing Loop.Web project and extend it: one ASP.NET Core app for the API, the portal and video conversion. This plan is based on the project summary and the calls the phone app makes. The Loop.Web code itself has not been reviewed, so check each “today” note against it.

![Loop backend](images/backend.png)

## Accounts and login

Only parents have accounts. A child is a profile inside a family, never a login, so no child password can open the portal.

| Role | Can do |
| --- | --- |
| Owner | Run the server: families, parents, backups |
| Parent | Manage their own family’s children, videos, lessons and limits |

**Portal:** keep cookie sign-in. Add a role check to every page.

**Phone app**

- An access token lasts 30 minutes. A refresh token lasts 90 days, is stored hashed, and changes on every use.
- Each phone has its own refresh token, so a parent can sign out a lost phone from the portal.
- Changing the password ends every session.
- An expired session stops syncing only. Saved videos keep playing.

**Close these first**

- [ ] Remove any default password from the `DefaultLogin` migration. Create the Owner through a setup page that works once.
- [ ] Allow 5 wrong passwords, then make each try wait longer, by account and by address
- [ ] Add password change, and password reset by the Owner or by email
- [ ] Read the token signing key from the environment, never from the repository
- [ ] Require sign-in to download any video
- [ ] Check the family on every read and write, not just the role

## Data model

Every family-owned row carries a `FamilyId`, even while each server has one family. Adding it later is painful.

| Table | Main fields | Status |
| --- | --- | --- |
| Family | Name, TimeZone (`Asia/Kolkata` at start) | New |
| User | FamilyId, Email, PasswordHash, Role | Extend |
| Device | UserId, Name, RefreshTokenHash, LastSeen | New |
| Child | FamilyId, Nickname, AgeGroup | New |
| ScreenLimit | ChildId, LoopMinutes, LearnMinutes, StartsOn, ChangedAt | New |
| Video | FamilyId, FileKey, Seconds, Version, Status, AddedBy | Extend Shorts |
| LoopVideo | VideoId, ChildId, Title | New |
| Chapter | FamilyId or empty for starter, Name, Info, Order | New |
| Lesson | ChapterId, Name, Minutes, Materials, NeedsGrownUp, Status | New |
| LessonAge | LessonId, AgeGroup | New |
| LessonStep | LessonId, Order, VideoId, Instruction, Tip, AudioKey | New |
| LessonProgress | ChildId, LessonId, LastStep, FinishedOn | New |
| DailyUsage | ChildId, DeviceId, Date, LoopSeconds, LearnSeconds | New |
| DeletedContent | Type, ItemId, ChangeNumber | Extend |

- Status is Draft, Converting, Ready or Failed. The phone only sees Ready.
- A lesson can be shown only with 2 or 3 Ready steps.
- Delete DailyUsage rows after 14 days. Keep only what the limit needs.
- The parent PIN stays on the phone and never reaches the server.

## API

Put new endpoints under `/api/v1`. Keep `/account/token` and `/api/sync` working until every phone has the new app.

| Endpoint | Purpose |
| --- | --- |
| `GET /api/health` | Server setup test: name and version, no sign-in |
| `POST /api/v1/auth/login` | Email, password, device name; returns both tokens |
| `POST /api/v1/auth/refresh` | Swap a refresh token for new ones |
| `POST /api/v1/auth/logout` | End this phone’s session |
| `GET /api/v1/children` | Profiles, limits and today’s minutes |
| `POST /api/v1/children` | Add a child |
| `PUT /api/v1/children/{id}` | Change nickname or age group |
| `PUT /api/v1/children/{id}/limits` | Change Loop or Learn minutes |
| `GET /api/v1/sync?after={number}` | Changes since that number, up to 200 at a time |
| `GET /api/v1/videos/{id}/file` | Video file; signed in, supports resuming |
| `PUT /api/v1/usage` | This phone’s totals for a date |
| `PUT /api/v1/progress` | Last finished step of a lesson |

**Sync answer**

```json
{
  "next": 1842,
  "more": false,
  "videos": [{ "id": 31, "version": 2, "seconds": 24, "bytes": 4100233 }],
  "loop": [{ "videoId": 31, "childIds": [1], "title": "Flying the new kite", "addedBy": "Papa" }],
  "chapters": [{ "id": 1, "name": "Paper", "info": "Fold, tear and build.", "order": 1 }],
  "lessons": [{
    "id": 7, "chapterId": 1, "name": "Fold a paper boat", "ages": ["5-8"],
    "minutes": 8, "materials": "1 sheet of paper", "needsGrownUp": false,
    "steps": [{ "order": 1, "videoId": 40, "say": "Fold the paper in half." }]
  }],
  "deleted": [{ "type": "video", "id": 12 }]
}
```

- **Change number, not time:** the server raises one counter on every change. Two changes in the same instant can’t be missed. Today’s app sends a timestamp.
- **Version:** goes into the saved file name, so a replaced video downloads again. This fixes bug 8.
- **Save order on the phone:** store the changes, download the files, then save `next`. A failure repeats safely and deletes nothing.

**Minutes used**

- Each phone sends its own total for the day, so sending twice does no harm.
- Minutes left = limit − other phones’ totals − this phone’s total.
- A day follows the family’s time zone, not the phone’s clock.
- A higher limit gets `StartsOn` tomorrow. A lower one starts today.

## Video uploads

Never serve an uploaded file as it arrived.

1. Accept MP4 or MOV up to 200 MB, in pieces, so a weak connection can resume. Today’s limit is 5 MB.
2. Check the real file type, not the file name.
3. Convert with FFmpeg to H.264 and AAC MP4, up to 1080 × 1920, 30 frames a second. Remove location and other hidden details.
4. Refuse more than 3 minutes for Loop or 60 seconds for a lesson step.
5. Save it under a random name outside the public web folder, then mark it Ready.

Run one conversion at a time as a background service, and restart unfinished ones when the app starts.

## Portal

Parents film on phones, so every page must work in a phone browser.

| Page | Change |
| --- | --- |
| Loop videos | Extend the Shorts page: upload status, title, who sees it |
| Lessons | New: details, ages, materials, 2–3 ordered steps, preview, show or hide |
| Children | New: nickname, age group, both limits, today’s minutes |
| Phones | New: list and sign out |
| Users | Owner only; add reset password |

Starter lessons are read-only. A parent can hide one or copy it to change it.

## Self-hosting

A family needs one command to start and one to back up.

- **Package:** Docker Compose with Loop.Web, SQL Server and a proxy that gets HTTPS certificates by itself.
- **Needs:** a domain name and an Intel or AMD computer. Microsoft’s SQL Server container doesn’t run on ARM boards such as a Raspberry Pi.
- **Starter lessons:** ship as a content pack that installs on first start and updates by version.
- **Backup:** nightly database backup and video copy, kept 7 days. Restore it once before trusting it.
- **Updates:** back up before applying database changes. Applying them at every start, as today, is risky without that.
- **Safer access:** offer a private network option, so the server needn’t face the internet.

## Work order

1. Review Loop.Web against this plan and correct it.
2. Close the login gaps, and put video files behind sign-in.
3. Add Family, Child and Device, and move existing users and shorts into one family.
4. Add the change number and `/api/v1/sync`, beside the old endpoint.
5. Build upload checks and conversion, then convert existing videos.
6. Add chapters, lessons and steps, with the lesson editor.
7. Add limits, usage and progress.
8. Package for self-hosting, with backup and restore.
9. Remove the old endpoints once no phone uses them.

**Tests that matter most**

- [ ] Family A can’t read, change or guess the ID of anything in family B
- [ ] A refresh token used twice ends that phone’s session
- [ ] Sync interrupted at any point loses and repeats nothing
- [ ] Two phones used by one child share one limit
- [ ] A renamed text file uploaded as `.mp4` is refused
- [ ] A backup restores on a clean computer

## Open questions

- Is `loop.coderons.com` live with real videos? If so, step 2 is urgent.
- Who hosts once you sell it? Running it for families means billing, support and India’s child data duties.
- Will starter lessons be recorded in Hindi or other languages? `LessonStep` then needs text and audio per language.
