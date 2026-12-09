# ManagementService
Provides all configuration for the application.

## Data
Owns all configuration data.

## Tasks
### Owning Scada configuration
    Tag configuration - CRUD tags, import, export.
    Alarm configuration - CRUD alarms
    Device configuration - CRUD device configuration 
    Historian configuration

### Manage containers (especially devices)
    Start/stop containers

### Backup import/export

## Interfaces

### Messages (MQ)
Updating services with new configurations.
In:
Out:
    Tag config updated
    Alarm config updated
    Device config updated
    Historian config updated

### HTTPS
Backend for angular application
In: CRUD configurations
Out: Read configuration

Out: Provide configuration for services.

# TagService
Holds active tag values. Provides tag values for the frontend.

## Data
Owns live tag data.

## Tasks
### Receive value updates from devices
    Update calculations

### Provide frontend with updates

## Interfaces

### Messages (MQ)
Updating tags with new values.
In:
    Value changed from DeviceServices
    Tag configuration change from ManagementService
Out:
    Write value to device (request-response) DeviceServices

### HTTPS
Backend for angular application
In: Write value (HTTP?)
Out: Read value (SignalR?)

In: Get latest value for a tag (startup).

# HistorianService
Owns historical data for tags.
Provides frontend with ristorical data.

## Data
Historical data. TimescaleDB.

## Tasks
### Receive value updates from devices
    Update historical data

### Provide frontend with historical data on request


## Interfaces

### Messages (MQ)
In:
    Value changed from DeviceServices
    Configuration changed from ManagementService

### HTTPS
Out: Get historical data for period 

# AlarmService
Owns alarm list.

## Data
Alarm list database table.

## Tasks
### Receive value updates from devices
    Evaluate alarms

### Provide frontend with alarm list

### Generate alarm events

## Interfaces

### Messages (MQ)

In:
    Value changed from DeviceServices
    Configuration changed from ManagementService
Out:
    Alarm event

### HTTPS
Out: Get historical alarms for tag in period 


# DeviceService(s)
Manages connection to the data source.


## Data
Device configuration

## Tasks
### Receive and evaluate data from device
    Deadband
    Send value changed events 

### State machine

## Interfaces

### Messages (MQ)

In:
    Device config changed from ManagementService
    Tag config changed from ManagementService
    Start/Stop from ManagementService
Out:
    Value changed

### HTTPS
In: Get configuration from Management 


## SimulatorDeviceService

## OpcUaDeviceService
See [opc-ua-device.fds.md](../src/Scada.OpcUaDeviceService/docs/specs/opc-ua-device.fds.md).

## ModbusDeviceService
