---
title: Tag watch
level: URS
area: TWT
status: Draft
owner: "@ivu"
version: 0.1.0
last_updated: 2026-12-25
---

# Tag watch — User Requirements

What Operators need to follow the current values of chosen tags while they run production, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Tag watch table:** a list of tags an Operator chose to follow, with the current value of each.
- **Current value:** the latest value the system received for a tag.

## Requirements

### Watching tags
- **URS-TWT-01** The Operator shall be able to add a configured tag to the Tag watch table.
- **URS-TWT-02** The Operator shall be able to remove a tag from the Tag watch table.
- **URS-TWT-03** The Operator shall be able to see the current value of each tag in the Tag watch table.
- **URS-TWT-04** The Operator shall be able to see the time of the last update of each tag in the Tag watch table.

## Out of scope
- Value history and trends — a later area.
- Writing values to a device from the Tag watch table.
- Alarms on watched tags — covered by [alarms.urs.md](alarms.urs.md).

## Open questions

## Changelog
- 0.1.0 2026-12-25 @ivu — Initial draft from the owner's request for a Tag watch table in the Production UI.
