---
name: loop-release-check
description: Use before giving a Loop build or server to any family, or when asked whether Loop is ready, safe or finished.
---

# Loop release check

Decide whether a build can go to a family. The answer is no until every check has passed on a real phone and a real server.

## How to run it

1. If `docs/loop/guidelines.md` and `docs/loop/backend-plan.md` exist, read their checks and add any that are missing below.
2. Build a clean Release version of the app and the server. Record the commit and any warnings.
3. Go through each check. Mark it **Pass**, **Fail** or **Not tested**, with the evidence.
4. Reading code is not a pass. If a check needs a phone, give the person the exact steps and mark it Not tested until they report back.

## Server

- No default or known password works.
- Repeated wrong passwords are slowed.
- A child has no way to sign in to the portal.
- Family A cannot read, change or guess anything of family B.
- A video link does not open without signing in.
- A renamed text file uploaded as `.mp4` is refused.
- A lost phone can be signed out from the portal.
- A backup restores on a clean computer.

## Loop

- It closes when its time ends and stays closed after a restart.
- Using all of Loop's time leaves Learn's minutes unchanged.
- Turning Loop off hides its tab.
- A new family with no videos sees screen 11, not a blank screen.

## Learn

- Each age group shows only its own lessons.
- A step stops on its last frame. Replay and Next step both work.
- When time ends, the current step finishes and is saved. Carry on works the next day.
- Every lesson with scissors, needles, glue, heat or small loose parts says "With a grown-up".
- Each step is read aloud for ages 3-4.

## Limits, offline and sync

- Both limits hold in airplane mode, after a restart, and after reinstalling and signing in again.
- More time does not apply today. Less time applies at once.
- Two phones used by one child share one limit.
- A saved lesson plays start to finish in airplane mode, including after sign-in has expired.
- Checking for videos in airplane mode deletes nothing and does not claim success.
- A deleted video disappears after sync. A replaced one plays the new version.
- Videos filmed on an iPhone and on an Android phone both play.

## Parent area

- The Settings tab always asks for the PIN, including after switching apps.
- After a PIN change, the old PIN is refused. Resetting a forgotten PIN keeps today's minutes.
- Sign-out keeps the server address.
- Full reset opens Server setup with an empty address. After signing in again, minutes and progress return.
- Signing in with a different account removes the first account's content.
- The setup guide tells parents to lock app installs, uninstalls, app storage and the phone's date and time.

## Before hosting other families' data

- A lawyer has reviewed parental consent and children's data for the launch country.
- The app holds no tracking, analytics or ad packages.
- A parent can delete the family and all its data.

## Report

Start with one line: **Ready** or **Not ready**. Then list failures, then untested checks, each with the next step. Use Ready only when nothing failed and nothing is untested.
