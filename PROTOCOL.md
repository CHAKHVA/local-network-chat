# Local Network Chat Protocol Specification

---

## Table of Contents

1. [Overview](#1-overview)
2. [Design Goals](#2-design-goals)
3. [Architecture](#3-architecture)
4. [Message Format](#4-message-format)
5. [Message Types](#5-message-types)
6. [Communication Workflow](#6-communication-workflow)
7. [State Transitions](#7-state-transitions)
8. [Error Handling](#8-error-handling)
9. [Assumptions and Limitations](#9-assumptions-and-limitations)

---

## 1. Overview

Local Network Chat protocol is a text-based, application-layer protocol designed for two-party chat communication over a local area network. It combines UDP broadcast for peer discovery with a TCP connection for reliable, ordered message exchange.

The protocol is inspired by the request/response model of HTTP and the connection lifecycle of FTP, but is purpose-built for interactive chat with a strict half-duplex (turn-based) message flow.

---

## 2. Design Goals

| Goal | Description                                                                |
|---|----------------------------------------------------------------------------|
| **Simplicity** | Human-readable wire format, easy to debug with standard tools              |
| **Reliability** | All chat messages are acknowledged before the next is sent                 |
| **Discoverability** | No pre-configured IP addresses required, peers are found via UDP broadcast |
| **Safety** | Connections are verified by UUID and time-bounded by a deadline            |
| **Clarity** | Every message carries an explicit type prefix, no implicit state inference |

---

## 3. Architecture

Protocol uses two transport protocols for different phases:

| Phase | Transport | Port | Purpose |
|---|---|---|---|
| Discovery | UDP | 45678 | Broadcast a connection request to the local network |
| All other phases | TCP | User-defined (default: 5001) | Reliable, ordered delivery of handshake and chat messages |

**Roles:**

- **Initiator** - the party that starts communication sends the UDP broadcast and listens for a TCP connection.
- **Recipient** - the party that receives the broadcast and, if it accepts, establishes the TCP connection.

---

## 4. Message Format

### 4.1 Frame Structure

Every message (regardless of transport) is encoded as a single **UTF-8 line** terminated by a newline character (`\n`):

```
<TYPE> <PAYLOAD>\n
```

| Field | Description |
|---|---|
| `TYPE` | Uppercase ASCII string identifying the message type (e.g. `TEXT`) |
| ` ` | A single space character separating type from payload |
| `PAYLOAD` | A JSON object containing message-specific fields |
| `\n` | Line feed (`0x0A`) marking the end of the frame |

**Example:**
```
TEXT {"content":"Hello, how are you?"}\n
```

### 4.2 Encoding Rules

- Encoding: **UTF-8**
- Line terminator: **LF only** (`\n`, `0x0A`) - not CRLF
- JSON payload: compact (no indentation, no trailing whitespace)
- DateTime values: **UTC** format - e.g. `"2026-05-19T10:05:00Z"`
- UUIDs: 32-character lowercase hex string with no hyphens

### 4.3 UDP vs TCP Transport

- Over **UDP**: the frame is sent as a single datagram. The receiver reads the entire datagram and trims any trailing `\n`.
- Over **TCP**: frames are sent as lines. The receiver reads until `\n` using a buffered `StreamReader`.

---

## 5. Message Types

### 5.1 DISCOVER (UDP only)

Sent by the Initiator as a UDP broadcast to announce a connection request.

**Direction:** Initiator -> broadcast (all hosts on LAN)

| Field | Type | Description |
|---|---|---|
| `nickname` | string | Nickname of the intended Recipient |
| `deadline` | string (UTC) | Point in time after which the request expires |
| `tcpPort` | integer | TCP port on which the Initiator is listening |
| `requestId` | string (UUID) | Randomly generated identifier for this request |

---

### 5.2 HANDSHAKE (TCP)

Sent by the Recipient immediately after establishing a TCP connection to the Initiator.

**Direction:** Recipient -> Initiator

| Field | Type | Description |
|---|---|---|
| `requestId` | string (UUID) | Must match the `requestId` from the DISCOVER message |

---

### 5.3 HANDSHAKE_ACK (TCP)

Sent by the Initiator when the HANDSHAKE is valid (correct UUID and deadline not expired).

**Direction:** Initiator -> Recipient

| Field | Type | Description |
|---|---|---|
| `message` | string | Human-readable welcome message |

---

### 5.4 HANDSHAKE_REJECT (TCP)

Sent by the Initiator when the HANDSHAKE is invalid.

**Direction:** Initiator -> Recipient

| Field | Type | Description |
|---|---|---|
| `reason` | string | Human-readable explanation of why the connection was rejected |

**Rejection reasons:**

| Reason | Cause |
|---|---|
| `"Expected HANDSHAKE"` | First TCP message was not a HANDSHAKE frame |
| `"Invalid requestId"` | UUID in HANDSHAKE does not match the active request |
| `"Deadline expired"` | Current time exceeds the deadline from DISCOVER |

---

### 5.5 TEXT (TCP)

Carries a chat message from one party to the other.

**Direction:** Initiator -> Recipient, or Recipient -> Initiator (alternating)

| Field | Type | Description |
|---|---|---|
| `content` | string | The text of the message |

---

### 5.6 TEXT_ACK (TCP)

Sent immediately upon receiving a TEXT message, confirming delivery before the receiver composes a reply.

**Direction:** opposite of the TEXT it acknowledges

| Field | Type | Description |
|---|---|---|
| `received` | boolean | Always `true` |

---

### 5.7 CLOSE (TCP)

Sent by either party to initiate graceful termination of the session.

**Direction:** either party -> the other

| Field | Type | Description |
|---|---|---|
| `reason` | string | Human-readable reason for closing |

---

### 5.8 CLOSE_ACK (TCP)

Sent in response to CLOSE, confirming the session is terminated.

**Direction:** opposite of the CLOSE it acknowledges

| Field | Type | Description |
|---|---|---|
| *(none)* | - | Empty JSON object `{}` |

---

## 6. Communication Workflow

### 6.1 Full Session Diagram

```
  INITIATOR                                           RECIPIENT
     |                                                    |
     |  [starts TCP listener on tcpPort]                  |
     |                                                    |
     |--------- DISCOVER (UDP broadcast) ---------------->|
     |         nickname, deadline, tcpPort, requestId     |
     |                                                    |
     |                              [user accepts? y/n]   |
     |                                                    |
     |<---------- TCP connect (SYN/ACK) ------------------|
     |                                                    |
     |<--------- HANDSHAKE -------------------------------|
     |         requestId                                  |
     |                                                    |
     | [verify UUID + deadline]                           |
     |                                                    |
     |--------- HANDSHAKE_ACK --------------------------->|  (if valid)
     |   OR                                               |
     |--------- HANDSHAKE_REJECT ------------------------>|  (if invalid)
     |                                                    |
     |============= CHAT PHASE (repeating) ===============|
     |                                                    |
     |--------- TEXT ------------------------------------>|
     |         content                                    |
     |                                                    |
     |<--------- TEXT_ACK --------------------------------|
     |                                                    |
     |<--------- TEXT ------------------------------------|
     |         content (reply)                            |
     |                                                    |
     |--------- TEXT_ACK -------------------------------->|
     |                                                    |
     |============= END OF CHAT PHASE ====================|
     |                                                    |
     |--------- CLOSE ----------------------------------->|  (either side)
     |         reason                                     |
     |                                                    |
     |<--------- CLOSE_ACK -------------------------------|
     |                                                    |
     |  [TCP connection closed]                           |
```

### 6.2 Half-Duplex Message Exchange

After handshake, the protocol enforces **strict alternation**:

1. Initiator sends `TEXT`
2. Recipient sends `TEXT_ACK` (delivery confirmation)
3. Recipient sends `TEXT` (reply)
4. Initiator sends `TEXT_ACK` (delivery confirmation)
5. Repeat from step 1

Neither party may send a second `TEXT` until they have received a `TEXT_ACK` for their previous one. This eliminates message ordering ambiguity and simplifies implementation.

### 6.3 Session Termination

Either party may send `CLOSE` at any point during the chat phase. The receiving party must respond with `CLOSE_ACK` before closing the TCP connection. This two-step close ensures the closing party knows the message was received.

---

## 7. State Transitions

### 7.1 Initiator States

```
[START]
   |
   v
[LISTENING] - TcpListener started, UDP broadcast sent
   |
   | TCP connection received (before deadline)
   v
[HANDSHAKING] - waiting for HANDSHAKE from Recipient
   |
   | HANDSHAKE received, UUID valid, deadline not expired
   v
[CHATTING] - alternating TEXT / TEXT_ACK exchange
   |
   | CLOSE sent or received
   v
[CLOSED]
```

### 7.2 Recipient States

```
[START]
   |
   v
[DISCOVERING] - listening on UDP port 45678
   |
   | DISCOVER received matching nickname, user accepts
   v
[CONNECTING] - TCP connect to Initiator
   |
   | TCP connected, HANDSHAKE sent
   v
[HANDSHAKING] - waiting for HANDSHAKE_ACK or HANDSHAKE_REJECT
   |
   | HANDSHAKE_ACK received
   v
[CHATTING] - alternating TEXT / TEXT_ACK exchange
   |
   | CLOSE sent or received
   v
[CLOSED]
```

---

## 8. Error Handling

| Scenario | Detected By | Response |
|---|---|---|
| Deadline expires before TCP connect | Initiator | Cancels `AcceptTcpClientAsync`, logs error, exits |
| Deadline expires after TCP connect | Initiator | Sends `HANDSHAKE_REJECT { reason: "Deadline expired" }` |
| Wrong UUID in HANDSHAKE | Initiator | Sends `HANDSHAKE_REJECT { reason: "Invalid requestId" }` |
| Non-HANDSHAKE as first TCP message | Initiator | Sends `HANDSHAKE_REJECT { reason: "Expected HANDSHAKE" }` |
| Connection rejected | Recipient | Logs reason, disconnects |
| No TEXT_ACK within 15 seconds | Either party | Logs timeout warning, closes connection |
| Malformed frame (no space separator) | Either party | Logs error, closes connection |
| Null payload after deserialization | Either party | Logs error, closes connection |
| Remote host disconnects unexpectedly | Either party | `ReceiveLineAsync` returns `null`, connection closed |
| DISCOVER received after deadline | Recipient | Silently ignored, continues listening |
| DISCOVER for a different nickname | Recipient | Silently ignored, continues listening |

---

## 9. Assumptions and Limitations

| Item | Description |
|---|---|
| **Network scope** | Designed for a single LAN segment. UDP broadcast does not cross routers. |
| **Single session** | Each Initiator process handles one session. After the session ends, the process exits. |
| **First responder wins** | If multiple Recipients share the same nickname, the Initiator accepts the first TCP connection that arrives. |
| **No encryption** | Messages are transmitted in plaintext. Protocol is not suitable for use over untrusted networks. |
| **No message length limit** | `StreamReader.ReadLineAsync` buffers until `\n`. Very long messages may impact performance. |
| **Clock synchronisation** | The deadline comparison relies on both machines having reasonably synchronised clocks. NTP is assumed. |
| **Platform** | Implemented and tested on .NET 10. |
| **IPv4 only** | UDP broadcast is an IPv4 mechanism. IPv6 multicast is not used. |
