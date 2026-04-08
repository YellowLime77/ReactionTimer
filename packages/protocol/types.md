# Reaction Timer Protocol

This document outlines the UDP discovery and TCP communication protocol between the Windows Master Controller and Android Node Clients.

## Protocol Structure
All messages over TCP and UDP are JSON serialized objects ending with a newline character (`\n`). 
TCP packets must be parsed line-by-line.

### Base Message Format
```json
{
  "type": "MESSAGE_TYPE",
  "payload": { ... }
}
```

## UDP Auto-Discovery (Port: 8888)

### `DISCOVER` (Laptop -> Broadcast)
Periodically broadcasted by the Windows Controller on the local network so phones can discover its IP address and TCP Port.

```json
{
  "type": "DISCOVER",
  "payload": {
    "serverName": "LaptopController",
    "tcpPort": 9999
  }
}
```

## TCP Communication (Port: As specified in DISCOVER, default: 9999)

### 1. Identify Client
When the Android client connects via TCP, it sends its identity.

### `IDENTIFY` (Android -> Laptop)
```json
{
  "type": "IDENTIFY",
  "payload": {
    "nodeId": "Phone_Left" // Or "Phone_Right", or unique MAC/ID
  }
}
```

### 2. Clock Synchronization (NTP-Style)
In order to calculate accurate sub-500ms reaction times, the client's clock is synced logically to the master clock at the start.

### `SYNC_REQ` (Android -> Laptop)
The client requests a time sync packet.
```json
{
  "type": "SYNC_REQ",
  "payload": {
    "t0": 1690000000000 // Client timestamp when sending the request
  }
}
```

### `SYNC_ACK` (Laptop -> Android)
The server responds immediately with its timestamp.
```json
{
  "type": "SYNC_ACK",
  "payload": {
    "t0": 1690000000000, // Original client send time
    "t1": 1690000000050, // Server receipt time
    "t2": 1690000000051  // Server send time
  }
}
```
*Client calculates network offset: `offset = ((t1 - t0) + (t2 - t3)) / 2` where `t3` is when `SYNC_ACK` is received.*

### 3. Game Loop Commands

### `STATE_CHANGE` (Laptop -> Android)
Usually for visual cues like changing background color from waiting -> GO or IDLE.

```json
{
  "type": "STATE_CHANGE",
  "payload": {
    "state": "IDLE" // "IDLE", "ANTICIPATION", "GO"
  }
}
```

### `TAP` (Android -> Laptop)
Fired the exact millisecond the user touches the screen (`ACTION_DOWN`). It sends the locally captured timestamp.
```json
{
  "type": "TAP",
  "payload": {
    "nodeId": "Phone_Left",
    "timestamp": 1690000000800 // The exact time of the tap based on Phone clock
  }
}
```
*Laptop then calculates reaction time using:*
`laptopTimeOfTap = phoneTimestamp + offset`
`reactionTime = laptopTimeOfTap - startTimeOfGoEvent`
