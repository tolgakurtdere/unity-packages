# com.tk.notification 0.2.1 Implementation Plan: a bad quiet-hours window, one failing request, a UTC fire time

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before every commit and before the tag. This patch has no separate spec: the plan is the design record.

**Goal:** fix findings 15 and 16 of the code review of 2026-12-09, checked against `faa3615` and approved by the owner on 2026-12-10.

## The defects and the fixes

1. **A quiet-hours hour outside 0-23 cancelled the whole reminder set (15).** The review's check found the real trigger: the shipped backend almost never throws (iOS clamps the interval, Android accepts an unknown channel), but `QuietHoursSettings.Apply` never validated its hours, so `new DateTime(..., EndHour, ...)` threw for 24 or a negative hour whenever a fire time fell inside the window. `ScheduleAll` cancelled the old set, then scheduled the new one under a single guard, and the funnel builds every request from the same launch time, so all of them threw. Scenario: remote config `quiet_hours_end = 24` (the sample bridge passes raw ints) and a launch at 22:30 left nothing scheduled and one log line.
   **Fix:** `Apply` reads an hour of 24 as midnight (so the motivating `22 → 24` works as `22 → 0`) and treats a window with any other hour outside 0-23 as disabled; the service logs a warning when such a window is set. `ScheduleAll` schedules each request under its own guard, so one rejected request costs only itself. A failed cancel still schedules nothing, since the old set may still be there.
2. **A UTC fire time was checked by its UTC hour (16).** The docs ask for device-local time, but nothing rejected or converted UTC, and both backends fire a UTC time at the right instant, so a UTC caller got the right fire time with the wrong window: at UTC+3 with 23→7, 20:30Z (23:30 local) was not shifted, and 04:30Z (07:30 local) was moved to 10:00 local.
   **Fix:** `ApplyQuietHours` converts a `DateTimeKind.Utc` time to local before applying the window. A request the window leaves alone is passed on unchanged; a shifted one is converted back, so a UTC request stays UTC (a custom backend that assumes one kind is not handed a mixed batch). `QuietHoursSettings.Apply` itself is unchanged for in-range hours (its `PreservesKind` test stays as it is).

No public API changes.

## Tests

EditMode, with `FakeNotificationBackend`, which gains two knobs: `ThrowOnScheduleCall` (the 1-based `Schedule` call that throws) and `ThrowOnCancelAll`.

| Test | Asserts |
| --- | --- |
| `QuietHoursSettingsTests.HourOutOfRange_IsANoOp` (4 cases: 22-25, -1-7, 25-7, 23-(-3)) | A fire time inside such a window is returned unchanged, without throwing |
| `QuietHoursSettingsTests.EndHour24_IsMidnight` / `StartHour24_IsMidnight` | 22-24 moves 22:30 to the next 00:00; 24-7 moves 02:30 to 07:00 |
| `QuietHoursSettingsTests.StartAtHour0_Shifts` / `EndAtHour0_ShiftsToTheNextMidnight` / `EndAtHour23_Shifts` | The 0 and 23 boundaries stay valid |
| `NotificationServiceTests.ScheduleAll_WithAQuietHourOutOfRange_SchedulesEveryRequestUnshifted` | 22-25 with a launch at 22:30: both requests scheduled unshifted, and the warning logged |
| `NotificationServiceTests.ScheduleAll_WithEndHour24_ShiftsToMidnight_WithNoWarning` | The motivating config works as 22-0, with no warning |
| `NotificationServiceTests.QuietHours_WithAStartOutOfRange_Warns` / `QuietHours_DisabledOrDefault_DoNotWarn` | The warning fires for a bad start, and not for a disabled window or the default |
| `NotificationServiceTests.ScheduleAll_OneRequestThatFails_DoesNotStopTheRest` | The second of three throws: the first and third are scheduled |
| `NotificationServiceTests.ScheduleAll_CancelAllFails_SchedulesNothing` | Guards the unchanged rule |
| `NotificationServiceTests.Schedule_UtcTimeInsideTheLocalQuietHours_IsShifted_AndStaysUtc` | 23:30 local given as UTC moves to 07:00 local the next morning, as a UTC time |
| `NotificationServiceTests.ScheduleAll_UtcTimeOutsideTheLocalQuietHours_PassesThroughUnchanged` | 07:30 local given as UTC is scheduled as it came, still UTC |

The two UTC tests use the machine's time zone on a fixed date (5 July 2026) and are inconclusive where that date's offset is zero (`Assume`), since UTC and local hours cannot differ there; the harness runs at UTC+3.

## Release

`package.json` 0.2.1; a `[0.2.1]` changelog entry; the package README (quiet hours, scheduling model, the delivery-time gotcha); the install pins in the package README, root `README.md` and `QUICKSTART.md`; the version in root `README.md` and `ROADMAP.md`; the EditMode count in `QUICKSTART.md`; this plan in `docs/README.md`. Then an independent review (Fable, high effort), the full gate in EditMode and PlayMode, and the owner's approval before the commit and the tag.

## Rulings

- **Task 1:** red on the current code: the four `HourOutOfRange` cases (two threw, two shifted), the out-of-range `ScheduleAll` test (nothing scheduled), the failing-request test (only the first scheduled) and both UTC tests failed on the expected assertions. `ScheduleAll_CancelAllFails_SchedulesNothing` passed: it pins the rule that a failed cancel schedules nothing.
- **Task 1, revised after the final review:** 24 reads as midnight, and any other out-of-range hour makes the window ignored rather than clamped. 24:00 is a real clock reading for midnight, so `22 → 24` has one meaning; 25 or -1 have none, and clamping them would guess. Cost if wrong: with another bad hour, reminders may land inside a quiet window the game meant to set, until the config is fixed.
- **Task 1:** a failed `CancelAll` still schedules nothing. Scheduling on top of an old set that may still be there would deliver both. Cost if wrong: no reminders for that launch, until the next `ScheduleAll`.
- **Task 2:** 9 single mutations over `QuietHoursSettings.cs` and `NotificationService.cs` (no range check; only the start or only the end checked; 24 allowed; no warning; the loop back under one guard; a failed cancel that goes on; no UTC conversion; an unshifted request rebuilt). All compiled; none survived; each failed only the tests it should, and every new test failed under at least one. The files were restored and their hashes matched.
- **Final review** (one fresh reviewer, Fable at high effort, which also simulated the old and new logic in .NET across 13 time zones and 400 dates): no Critical finding. Re-graded:
  - *Important, fixed:* only an out-of-range end hour ever threw; an out-of-range start hour gave, by accident, a working window (`-1 → 7` or `24 → 7` acted as `0 → 7`), which the first fix silently ignored, and the changelog said a negative hour threw. 24 now reads as midnight, which also makes the motivating `22 → 24` work as the designer meant; the changelog states what changes for other out-of-range starts.
  - *Minor, fixed:* no test pinned hour 0 or 23 (an `IsHour` lower bound off by one survived); the warning's start clause and its `Enabled` condition were untested; a shifted UTC request reached the backend as `Local`, so a batch could mix kinds for a custom backend (it now stays UTC); the UTC tests read `DateTime.Today` twice (now a fixed date); the range rule was written twice (the setter now uses the struct's internal `HasValidHours`); the warning text for negative hours; docs ("never throws", "pure function of the time", "not affected by time zone travel"); a changelog line on per-request exception logs.
- **Final pass:** 14 single mutations over both files (no validity check; 24 not read as midnight; `IsHour` off by one at 0 or allowing 24; only the start or only the end validated; raw hours used for wrapping; no warning, or a warning for a disabled window; the loop under one guard; a failed cancel that goes on; no UTC conversion; a shifted UTC request left local; an unshifted request rebuilt). All compiled; 12 failed only the tests they should, and every new test failed under at least one. Two survived, both equivalent in practice: `IsHour` allowing 24 never sees a 24 (it is read as 0 first), and an unshifted UTC request rebuilt from its round trip carries the same values, except in a repeated local hour at a DST fall-back, where the round trip can move the instant; the early return keeps an untouched request exactly as given there, which a machine-independent test cannot reach. The files were restored and their hashes matched. Package counts: 53 notification tests (from 36), 737 EditMode, 10 PlayMode.
