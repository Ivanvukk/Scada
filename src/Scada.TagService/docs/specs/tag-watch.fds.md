---
title: Tag watch
level: FDS
area: TWT
project: Scada.TagService
parents: [URS-TWT-01, URS-TWT-02, URS-TWT-03, URS-TWT-04]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-25
---

# Tag watch — Functional Design

The system keeps the current value of each tag and shows the tags an Operator chose to follow in the Production UI.

## Terms
- **TagService:** the service [PROPOSED] that keeps current values and offers them to the Production UI.
- **Tag value message:** a message from a device service that carries the value, quality, and timestamp of a tag.
- **Current value:** the value, quality, and timestamp of the latest tag value message the TagService received for a tag.
- **Configured tag:** a tag defined in the system configuration.
- **Tag watch view:** the view of the Production UI that shows the Tag watch table, opened by its Tag watch tab.
- **Watch list:** the tags an Operator chose to follow in one browser.
- **Watched tag:** a tag in the watch list.

## Requirements

### FDS-TWT-01 Current values · from URS-TWT-03, URS-TWT-04
- **FDS-TWT-01.1** When the TagService receives a tag value message from a device service, it shall keep its value, quality, and timestamp as the tag's current value.
- **FDS-TWT-01.2** The TagService shall keep current values in memory only, so that a restart discards them.

### FDS-TWT-02 Data for the Production UI · from URS-TWT-01, URS-TWT-03, URS-TWT-04
- **FDS-TWT-02.1** When the Production UI asks for the configured tags, the TagService shall return the configured tags.
- **FDS-TWT-02.2** When the Production UI asks for the current values of tags, the TagService shall return the current values of the requested tags.

### FDS-TWT-03 Tag watch table · from URS-TWT-03, URS-TWT-04
- **FDS-TWT-03.1** The Production UI shall show in the Tag watch view a table with one row per watched tag.
- **FDS-TWT-03.2** The Production UI shall show in the Tag watch table the columns tag name, current value, and time of last update.
- **FDS-TWT-03.3** If the current value of a watched tag has Bad quality, then the Production UI shall show the text "Bad quality" in place of the value.
- **FDS-TWT-03.4** If the TagService holds no current value for a watched tag, then the Production UI shall show the text "No value" in place of the value.
- **FDS-TWT-03.5** If a watched tag is no longer a configured tag, then the Production UI shall keep its row with the text "Tag not found".
- **FDS-TWT-03.6** The Production UI shall show as time of last update the timestamp carried in the current value.
- **FDS-TWT-03.7** The Production UI shall show an array or structure value as compact JSON text.
- **FDS-TWT-03.8** The Production UI shall show the time of last update in the browser's local time zone.
- **FDS-TWT-03.9** If the watch list is empty, then the Production UI shall show the text "No watched tags" in the Tag watch view.

### FDS-TWT-04 Watch list · from URS-TWT-01, URS-TWT-02
- **FDS-TWT-04.1** When the Operator starts to add a tag, the Production UI shall offer the configured tags from the TagService to choose from.
- **FDS-TWT-04.2** When the Operator chooses a configured tag to add, the Production UI shall add it to the watch list.
- **FDS-TWT-04.3** When the Operator removes a tag from the Tag watch table, the Production UI shall remove it from the watch list.
- **FDS-TWT-04.4** The Production UI shall keep the watch list in the browser, with no storage on a server.
- **FDS-TWT-04.5** When the Production UI is reloaded in a browser, it shall show in the Tag watch view the watch list kept in that browser.
- **FDS-TWT-04.6** If the Operator chooses a tag that is already in the watch list, then the Production UI shall leave the watch list unchanged.
- **FDS-TWT-04.7** When the Tag watch view opens, the Production UI shall load the configured tags from the TagService once for that opening.
- **FDS-TWT-04.8** If the watch list holds 100 tags, then the Production UI shall refuse to add another tag and show the text "At most 100 watched tags".
- **FDS-TWT-04.9** When the Operator types in the tag picker, the Production UI shall offer only the configured tags whose name contains the typed text.

### FDS-TWT-05 Refresh · from URS-TWT-03, URS-TWT-04
- **FDS-TWT-05.1** While the Tag watch view is shown, the Production UI shall refresh the current values every 1 s.

### FDS-TWT-06 TagService not reachable or failing · from URS-TWT-03, URS-TWT-04
- **FDS-TWT-06.1** If the TagService cannot be reached, then the Production UI shall show in the Tag watch view a message that the TagService cannot be reached.
- **FDS-TWT-06.2** If the TagService returns a server error, then the Production UI shall show in the Tag watch view that the request failed.
- **FDS-TWT-06.3** While the TagService cannot be reached, the Production UI shall hide the Tag watch table.
- **FDS-TWT-06.4** While requests to the TagService keep failing, the Production UI shall show a single failure message for the repeated failures.

### FDS-TWT-07 Start-up · from URS-TWT-03
- **FDS-TWT-07.1** If the message broker cannot be reached when the TagService starts, then the TagService shall retry the connection every 5 s.

## Out of scope
- Value history and trends — a later area.
- Writing values to a device from the Tag watch table — excluded by the URS.
- Alarms on watched tags — covered by the alarm requirements.
- The Tag watch tab of the Production UI — see [production-ui.fds.md](../../../Scada.ProductionUi/docs/specs/production-ui.fds.md).

## Open questions
- ~~**Q-01** @ivu — How is a value with Bad quality shown? Default: the value cell is empty, with the text "Bad quality".~~ Decided 2026-12-25: default accepted, FDS-TWT-03.3.
- ~~**Q-02** @ivu — What is shown for a watched tag with no current value since the TagService started? Default: "No value".~~ Decided 2026-12-25: default accepted, FDS-TWT-03.4.
- ~~**Q-03** @ivu — What happens to a watched tag that was deleted from the configuration? Default: the row stays with "Tag not found" until the Operator removes it.~~ Decided 2026-12-25: default accepted, FDS-TWT-03.5.
- ~~**Q-04** @ivu — Is the time of last update the device timestamp in the value or the time the TagService received it? Default: the timestamp in the value.~~ Decided 2026-12-25: default accepted, FDS-TWT-03.6.
- ~~**Q-05** @ivu — How are array and structure values shown? Default: as compact JSON text.~~ Decided 2026-12-25: default accepted, FDS-TWT-03.7.
- ~~**Q-06** @ivu — Is the time shown in the browser's local time zone? Default: yes, like the Jobs view.~~ Decided 2026-12-25: default accepted, FDS-TWT-03.8.

## Changelog
- 0.3.0 2026-12-25 @ivu — Owner decisions 2026-12-25: tag list loaded per opening (04.7), limit 100 (04.8), picker filter (04.9), table hidden while unreachable (06.3), one failure message (06.4), broker retry at start (07.1).
- 0.2.0 2026-12-25 @ivu — Owner decisions 2026-12-25: Q-01 to Q-06 defaults accepted (03.3 to 03.8), empty list text (03.9), no duplicate tags (04.6).
- 0.1.0 2026-12-25 @ivu — Initial draft: FDS-TWT-01 to 06, Q-01 to Q-06.
