---
title: Configuration UI
level: FDS
area: UI
project: Scada.ManagementService
parents: [URS-DAQ-01, URS-DAQ-02, URS-DAQ-03, URS-DAQ-04, URS-DAQ-05, URS-DAQ-12, URS-DAQ-16, URS-DAQ-17]
status: Draft
owner: "@ivu"
version: 0.15.0
last_updated: 2026-12-21
---

# Configuration UI — Functional Design

The configuration UI lets the Process engineer list, create, view, update, and delete devices and tags in a browser, using only the configuration interface of ManagementService ([ADR-0003](../../../../docs/adr/0003-configuration-ui-react.md)).

## Terms

Device configuration, Tag configuration, Enabled flag, Configuration interface, Default value, and Valid configuration have the meaning given in [device-configuration.fds.md](device-configuration.fds.md).

- **Configuration UI:** the screens of ManagementService for devices and tags, served by ManagementService at its own address.
- **Process engineer:** the role defined in the URS ([configuration.urs.md](../../../../docs/requirements/configuration.urs.md)).
- **Machine description, Report time:** as defined in [machine-description.fds.md](machine-description.fds.md). Listed variable: a variable that the Machine description lists for an Interface or a component (FDS-CMP-03.13).
- **Reported error:** a configuration error or a request-invalid report that the configuration interface returns for a create or update request.

## Requirements

### FDS-UI-01 Serving the UI · from URS-DAQ-01
- **FDS-UI-01.1** The ManagementService shall serve the configuration UI at the same address as the configuration interface.
- **FDS-UI-01.2** The configuration UI shall offer the Process engineer no login.
- **FDS-UI-01.3** The configuration UI shall work in the current versions of Chrome, Edge, and Firefox.
- **FDS-UI-01.4** The configuration UI shall show all its texts in English.
- **FDS-UI-01.5** The configuration UI shall show a neutral gray theme and use color only to show states such as errors.
- **FDS-UI-01.6** The configuration UI shall offer the tabs Devices and Tags to switch between the device list and the tag list.
- **FDS-UI-01.7** When the Process engineer opens the root address, the configuration UI shall show the device list.

### FDS-UI-02 Device list · from URS-DAQ-01
- **FDS-UI-02.1** When the Process engineer opens the device list, the configuration UI shall show every stored device configuration with its name and enabled flag.
- **FDS-UI-02.2** When the Process engineer opens one device from the list, the configuration UI shall show all items of its device configuration.
- **FDS-UI-02.3** If the configuration interface reports that an opened device does not exist, then the configuration UI shall show that the device does not exist.
- **FDS-UI-02.4** When the Process engineer opens the device list, the configuration UI shall show the device type of every listed device.
- **FDS-UI-02.5** When the Process engineer opens the device list, the configuration UI shall sort the devices by name.
- **FDS-UI-02.6** The configuration UI shall show at most 100 devices per page of the device list.
- **FDS-UI-02.7** If no device configuration is stored, then the configuration UI shall show that no device is stored.
- **FDS-UI-02.8** When the Process engineer opens a device, the configuration UI shall show each settings item with the label and value that the device form uses.

### FDS-UI-03 Device form · from URS-DAQ-01
- **FDS-UI-03.1** The configuration UI shall offer a form to create a device configuration with every item of the device configuration.
- **FDS-UI-03.2** When the Process engineer saves a new device configuration and the configuration interface accepts it, the configuration UI shall show the stored device configuration.
- **FDS-UI-03.3** When the Process engineer opens the form of an existing device, the configuration UI shall fill it with the stored items of that device.
- **FDS-UI-03.4** When the Process engineer saves a changed device configuration and the configuration interface accepts it, the configuration UI shall show the stored device configuration.
- **FDS-UI-03.5** When the Process engineer cancels the device form, the configuration UI shall send nothing and return to the previous screen.
- **FDS-UI-03.6** When the Process engineer chooses the device type of a new device, the configuration UI shall fill the settings with the default settings of that device type.
- **FDS-UI-03.7** Where the device type has settings items, the configuration UI shall offer each settings item as its own input limited to its allowed values.
- **FDS-UI-03.8** The configuration UI shall offer, next to each settings item, an explanation with its allowed values, unit, and default.
- **FDS-UI-03.9** If a stored device lacks a settings item, then the configuration UI shall show its default and save the item only when the Process engineer sets it.
- **FDS-UI-03.10** When the Process engineer saves the settings of a device, the configuration UI shall keep every stored settings item that it does not offer as an input.
- **FDS-UI-03.11** If the stored settings of a device cannot be read as settings items, then the configuration UI shall offer them as text to edit.

### FDS-UI-04 Device delete · from URS-DAQ-01
- **FDS-UI-04.1** When the Process engineer deletes a device and the configuration interface accepts it, the configuration UI shall no longer show that device in the device list.
- **FDS-UI-04.2** If the configuration interface reports that a device to delete does not exist, then the configuration UI shall show that the device does not exist.
- **FDS-UI-04.3** When the Process engineer chooses to delete a device, the configuration UI shall ask for confirmation naming that device before it sends the delete.

### FDS-UI-05 Tag list · from URS-DAQ-02
- **FDS-UI-05.1** When the Process engineer opens the tag list, the configuration UI shall show every stored tag configuration with its name and enabled flag.
- **FDS-UI-05.2** When the Process engineer opens the tag list, the configuration UI shall include the tag configurations whose device was deleted.
- **FDS-UI-05.3** When the Process engineer opens one tag from the list, the configuration UI shall show all items of its tag configuration.
- **FDS-UI-05.4** If the configuration interface reports that an opened tag does not exist, then the configuration UI shall show that the tag does not exist.
- **FDS-UI-05.5** When the Process engineer opens the tag list, the configuration UI shall show the device name of every listed tag that has a device.
- ~~**FDS-UI-05.6** If the device of a listed tag was deleted, then the configuration UI shall show "device deleted" in place of the device name.~~ Replaced by FDS-UI-05.14 (owner decision 2026-12-21, UI check).
- **FDS-UI-05.7** Where the Process engineer selects a device in the tag list, the configuration UI shall list only the tags of that device.
- **FDS-UI-05.8** When the Process engineer opens the tag list, the configuration UI shall sort the tags by name.
- **FDS-UI-05.9** The configuration UI shall show at most 100 tags per page of the tag list.
- **FDS-UI-05.10** If no tag configuration is stored, then the configuration UI shall show that no tag is stored.
- ~~**FDS-UI-05.11** If a listed tag has no device, then the configuration UI shall show "no device" in place of the device name.~~ Replaced by FDS-UI-05.15 (owner decision 2026-12-21, UI check).
- ~~**FDS-UI-05.12** If an opened tag has no device, then the configuration UI shall show "no device" in place of the device name.~~ Replaced by FDS-UI-05.16 (owner decision 2026-12-21, UI check).
- **FDS-UI-05.13** Where the Process engineer selects "No device" in the tag list, the configuration UI shall list only the tags without a device.
- **FDS-UI-05.14** If the device of a listed tag was deleted, then the configuration UI shall show "Device deleted" in place of the device name.
- **FDS-UI-05.15** If a listed tag has no device, then the configuration UI shall show "No device" in place of the device name.
- **FDS-UI-05.16** If an opened tag has no device, then the configuration UI shall show "No device" in place of the device name.

### FDS-UI-06 Tag form · from URS-DAQ-02
- **FDS-UI-06.1** The configuration UI shall offer a form to create a tag configuration with every item of the tag configuration, including its device.
- **FDS-UI-06.2** When the Process engineer saves a new tag configuration and the configuration interface accepts it, the configuration UI shall show the stored tag configuration.
- **FDS-UI-06.3** When the Process engineer opens the form of an existing tag, the configuration UI shall fill it with the stored items of that tag.
- **FDS-UI-06.4** When the Process engineer saves a changed tag configuration and the configuration interface accepts it, the configuration UI shall show the stored tag configuration.
- **FDS-UI-06.5** Where the Process engineer edits a tag, the configuration UI shall allow selecting another device for that tag.
- **FDS-UI-06.6** If the configuration interface reports that the device of a new tag does not exist, then the configuration UI shall show that the device does not exist.
- **FDS-UI-06.7** When the Process engineer cancels the tag form, the configuration UI shall send nothing and return to the previous screen.
- **FDS-UI-06.8** If the configuration interface reports that an edited tag does not exist, then the configuration UI shall show that the tag does not exist.
- **FDS-UI-06.9** When the Process engineer saves a new tag without selecting a device, the configuration UI shall send the tag without a device.
- **FDS-UI-06.10** When the Process engineer saves an edited tag without a selected device, the configuration UI shall send the tag without a device.

### FDS-UI-07 Tag delete · from URS-DAQ-02
- **FDS-UI-07.1** When the Process engineer deletes a tag and the configuration interface accepts it, the configuration UI shall no longer show that tag in the tag list.
- **FDS-UI-07.2** If the configuration interface reports that a tag to delete does not exist, then the configuration UI shall show that the tag does not exist.
- **FDS-UI-07.3** When the Process engineer deletes a device, the configuration UI shall keep that device's tags in the tag list.
- **FDS-UI-07.4** When the Process engineer chooses to delete a tag, the configuration UI shall ask for confirmation naming that tag before it sends the delete.

### FDS-UI-08 Stop and start reading a device · from URS-DAQ-03
- **FDS-UI-08.1** The device form shall let the Process engineer set the enabled flag of the device.
- **FDS-UI-08.2** When the Process engineer saves a device with the enabled flag changed, the configuration UI shall keep all other items of the device configuration as they were.

### FDS-UI-09 Stop and start reading a tag · from URS-DAQ-04
- **FDS-UI-09.1** The tag form shall let the Process engineer set the enabled flag of the tag.
- **FDS-UI-09.2** When the Process engineer saves a tag with the enabled flag changed, the configuration UI shall keep all other items of the tag configuration as they were.

### FDS-UI-10 Reported errors · from URS-DAQ-05
- **FDS-UI-10.1** If the configuration interface reports configuration errors for a save, then the configuration UI shall show every reported error.
- **FDS-UI-10.2** The configuration UI shall show each reported configuration error at the form field of the item that the error names.
- **FDS-UI-10.3** If the configuration interface reports that a request is invalid, then the configuration UI shall show that the request is invalid.
- ~~**FDS-UI-10.4** If the configuration interface reports errors for a save, then the configuration UI shall show the stored configuration as unchanged.~~ Struck: owner 2026-12-17: the form keeps the entered values instead (FDS-UI-10.5).
- **FDS-UI-10.5** If the configuration interface reports errors for a save, then the configuration UI shall keep the values entered in the form.
- **FDS-UI-10.6** The configuration UI shall show only the configuration errors that the configuration interface reports.
- **FDS-UI-10.7** The configuration UI shall name each reported configuration error by the label of its form field, not by the item name.

### FDS-UI-11 Interface not reachable or failing · from URS-DAQ-05
- **FDS-UI-11.1** If the configuration interface cannot be reached, then the configuration UI shall show a message that the configuration cannot be reached.
- **FDS-UI-11.2** If the configuration interface returns a server error, then the configuration UI shall show that the request failed.
- **FDS-UI-11.3** If the configuration interface returns a response that no other line of this FDS covers, then the configuration UI shall show that the request failed.

### FDS-UI-12 Machine description · from URS-DAQ-16
- **FDS-UI-12.1** Where a device has the Interface profile Euromap77 or a Machine description, the configuration UI shall show a Machine description section on the device detail page.
- **FDS-UI-12.2** The configuration UI shall show the Report time in the Machine description section.
- **FDS-UI-12.3** The configuration UI shall show each Interface of the Machine description with its identification items.
- **FDS-UI-12.4** The configuration UI shall show the components present in each Interface of the Machine description.
- **FDS-UI-12.5** The configuration UI shall show the facets of the Machine description.
- **FDS-UI-12.6** If a device has no Machine description, then the configuration UI shall show "No Machine description yet" in the Machine description section.
- **FDS-UI-12.7** Where the configuration UI has no label for an identification item, the configuration UI shall show the item name as reported.
- ~~**FDS-UI-12.8** When the Process engineer presses Discover, the configuration UI shall request a new Machine description through the configuration interface.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-UI-12.9** When the configuration interface accepts a request for a new Machine description, the configuration UI shall show "Discovery requested".~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- **FDS-UI-12.10** When the Process engineer presses Refresh, the configuration UI shall load the latest Machine description again.
- **FDS-UI-12.11** The configuration UI shall load the Machine description only when the device detail page opens or the Process engineer presses Refresh.
- **FDS-UI-12.12** The configuration UI shall show each Interface of the Machine description as a tree of its components, nested components, and listed variables.
- **FDS-UI-12.13** When the configuration UI shows the Machine description, it shall show every branch of each Interface tree collapsed.

### FDS-UI-13 Automatic discovery setting · withdrawn
- ~~**FDS-UI-13.1** The device form shall offer the Automatic discovery setting of an OPC UA device as a switch that is on by default.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).

### FDS-UI-14 Tags from the Machine description · from URS-DAQ-17
- **FDS-UI-14.1** The configuration UI shall show, for each Interface and each component in the Machine description, its listed variables.
- **FDS-UI-14.2** When the Process engineer presses Create tag at a listed variable, the configuration UI shall open the tag form with the device, name, Tag address, and data type filled in.
- **FDS-UI-14.3** The configuration UI shall fill in the tag name as the device name, the component or Interface name, and the variable name, separated by dots.
- **FDS-UI-14.4** The configuration UI shall fill in the data type from the reported data type of the variable, with an Enumeration as Int32 and a Structure or an array as Json.
- **FDS-UI-14.5** The tag form shall show the syntax of a browse path Tag address as help.
- **FDS-UI-14.6** If an Interface of the Machine description has no Variable list, then the configuration UI shall show that Interface without variables.

### FDS-UI-15 Tag tree · from URS-DAQ-02
- **FDS-UI-15.1** The tag list shall offer a choice between the List view and the Tree view.
- **FDS-UI-15.2** Where the Tree view is selected, the configuration UI shall show the tags as a tree whose branches are the parts of the tag name between dots.
- **FDS-UI-15.3** Where the Tree view is selected, the configuration UI shall show every tag of the selected device filter without splitting the tags into pages.
- **FDS-UI-15.4** Where the Tree view is selected, the configuration UI shall sort the branches and tags of each level by name.
- **FDS-UI-15.5** When the Process engineer opens a tag from the Tree view, the configuration UI shall show all items of its tag configuration.
- **FDS-UI-15.6** When the Process engineer opens the tag list, the configuration UI shall show the List view.
- **FDS-UI-15.7** When the configuration UI shows the Tree view, it shall show every branch collapsed.
- **FDS-UI-15.8** Where a branch and a tag of one level have the same name, the configuration UI shall show the branch before the tag.

### FDS-UI-16 Reconnect on failed discovery setting · from URS-DAQ-12
- **FDS-UI-16.1** The device form shall offer the Reconnect on failed discovery setting of an OPC UA device as a switch that is on by default.

## Out of scope
- Creating several tags from the Machine description in one step — later, owner decision 2026-12-22.
- Tags of a removed component or a renamed Interface — handled manually by the Process engineer, owner decision 2026-12-22.
- A warning for an old Machine description — only the Report time is shown, owner decision 2026-12-22.
- A discovery requested while the device is not Connected — accepted risk: nothing new arrives and the old Report time stays visible (owner decision 2026-12-22).
- Paging on the server for very large tag counts — owner decision 2026-12-17, not now.
- Sorting lists by columns other than the name — owner decision 2026-12-17, not in the first version.
- Login and roles — no authentication yet (ADR-0003, [device-configuration.fds.md](device-configuration.fds.md)).
- Operator screens, live values, and alarms — separate client, decided later (ADR-0003).
- Import and export, start and stop commands, concurrent change rejection, audit trail, alarm configuration — out of scope in [device-configuration.fds.md](device-configuration.fds.md).
- New configuration operations — a screen that needs one first gets it in the device-configuration FDS and SDS (ADR-0003).

- No free-text filter in the lists, and no unsaved-changes warning when leaving a form (owner 2026-12-17).
- No response-time limit for a screen (owner 2026-12-17).

## Open questions
- ~~**Q-01**~~ Resolved 2026-12-17: device type for devices, device name for tags (FDS-UI-02.4, 05.5).
- ~~**Q-02**~~ Resolved 2026-12-17: show "device deleted" (FDS-UI-05.6).
- ~~**Q-03**~~ Resolved 2026-12-17: yes, by a device selector (FDS-UI-05.7).
- ~~**Q-04**~~ Resolved 2026-12-17: sorted by name, 100 rows per page, no filter (FDS-UI-02.5, 02.6, 05.8, 05.9).
- ~~**Q-05**~~ Resolved 2026-12-17: yes, naming the device or tag (FDS-UI-04.3, 07.4).
- ~~**Q-06**~~ Resolved 2026-12-17: no warning (Out of scope).
- ~~**Q-07**~~ Resolved 2026-12-17: message that the configuration cannot be reached (FDS-UI-11.1).
- ~~**Q-08**~~ Resolved 2026-12-17: current Chrome, Edge, Firefox, English, no time limit (FDS-UI-01.3, 01.4).

## Changelog
- 0.11.0 2026-12-21 @ivu — Owner decision (UI check): new 02.8, 05.13, 10.7, capitalised texts 05.6/05.11/05.12 replaced by 05.14 to 05.16, Out of scope reworded to "No free-text filter".
- 0.10.0 2026-12-20 @ivu — Owner decision: tags without a device, new 05.11, 05.12, 06.9, 06.10.
- 0.2.0 2026-12-17 @ivu — Owner answers Q-01 to Q-08, 10.4 struck, new lines 01.3-01.4, 02.4-02.6, 04.3, 05.5-05.9, 07.4, 10.5, 11.1.
- 0.3.0 2026-12-17 @ivu — Owner accepted suggestions: empty lists (02.7, 05.10), only reported errors shown (10.6).
- 0.4.0 2026-12-17 @ivu — Owner decisions: gray theme (01.5, from SDS Q-08), sorting by other columns out of scope.
- 0.5.0 2026-12-17 @ivu — Owner decisions on SDS risks: server error shown (11.2), any other unexpected response shown the same way (11.3), paging on the server out of scope.
- 0.6.0 2026-12-17 @ivu — Owner accepted SDS Q-09: tabs (01.6), root shows device list (01.7), cancel sends nothing (03.5, 06.7).
- 0.1.0 2026-12-17 @ivu — First draft from ADR-0003: FDS-UI-01 to 10, Q-01 to Q-08.
- 0.7.0 2026-12-18 @ivu — Owner decision: a new device gets the default settings of its type (03.6), only on new, not on edit.
- 0.8.0 2026-12-18 @ivu — Owner decision: settings items as inputs with help (03.7, 03.8), missing items stay missing on edit (03.9), unknown items kept (03.10), unreadable settings as text (03.11).
- 0.9.0 2026-12-20 @ivu — Owner decision: an edited tag that does not exist is shown as such (06.8).
- 0.12.0 2026-12-22 @ivu — Owner decision 2026-12-22: Machine description section (12.1 to 12.11), Automatic discovery switch (13.1), tags from the Machine description (14.1 to 14.5).
- 0.12.1 2026-12-22 @ivu — Owner decision: 14.4 maps an array to Json.
- 0.13.0 2026-12-22 @ivu — Owner decision 2026-12-22: Machine description as a tree (12.12, 12.13), tag tree view (15.1 to 15.7).
- 0.14.0 2026-12-22 @ivu — Owner decisions 2026-12-22: discovery is always automatic (12.8, 12.9, 13.1 withdrawn), Interface without variables (14.6), branch before tag (15.8).
- 0.15.0 2026-12-22 @ivu — Owner decision 2026-12-22: Reconnect on failed discovery switch (16.1).
