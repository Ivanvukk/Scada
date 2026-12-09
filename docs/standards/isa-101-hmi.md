---
standard: ANSI/ISA-101.01 — Human Machine Interfaces for Process Automation Systems
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# ISA-101 — HMI design

## Summary
ISA-101 defines how to design, build, and maintain **operator screens (HMIs)** so that operators keep **situational awareness** and spot abnormal situations quickly. Like ISA-18.2, it follows a lifecycle: an HMI philosophy, a style guide, a toolkit, then design, operation, and maintenance. Its best-known ideas are a **display hierarchy** (overview → detail) and the "high-performance HMI" style. That style uses muted gray backgrounds, and reserves color for abnormal states and alarms, so that problems stand out.

## Key content
- **HMI philosophy and style guide:** site rules for colors, symbols, fonts, navigation, and alarm presentation.
- **Display hierarchy:**
  - Level 1: the overview of the whole area of responsibility.
  - Level 2: unit or process-area control.
  - Level 3: equipment detail.
  - Level 4: diagnostics.
- **Color use:** neutral by default. Bright colors only for alarms and abnormal states, and never color alone (also shape or text, for color-blind users).
- **Analog indicators and trends** over raw numbers, so operators can see whether a value is normal.
- **Navigation:** few clicks to any display, with consistent placement.
- **Alarm presentation:** consistent with ISA-18.2 (priority shown by color plus shape).
- **Performance:** screen update and call-up times.

## Relevance for our system
- The **frontend** is not built yet, so this is the right time to decide.
- It is closely linked with ISA-18.2: alarm presentation, the alarm summary, and the shelved-alarms display.
- The system URS freshness requirement (values ≤ 2 s old) is related to its display performance goals.

## What compliance would mean for us
- The product ships with a style guide and display templates that follow ISA-101, and supports the display hierarchy.
- The site-specific HMI philosophy remains the customer's work, but our toolkit must support it (configurable colors, symbols, and navigation).
