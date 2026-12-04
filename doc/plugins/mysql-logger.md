[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# MySQL Logger plugin

GUID `B68CF064-9299-4765-AC08-ACB49F93F892` · Stage: notification

Writes session events to a MySQL database. The configuration dialog can create the
tables.

## Event mode (`EventMode`)

One row per event in table `pGinaLog`:

```sql
CREATE TABLE pGinaLog (TimeStamp DATETIME, Host TINYTEXT, Ip VARCHAR(15),
                       Machine TINYTEXT, Message TEXT);
```

Select the events to log: logon, logoff (default), lock, unlock, console
connect/disconnect, remote connect/disconnect, remote control.

## Session mode (`SessionMode`)

One row per session (login and logout time) in the session table:

```sql
CREATE TABLE <table> (dbid BIGINT NOT NULL AUTO_INCREMENT, loginstamp DATETIME NOT NULL,
  logoutstamp DATETIME NOT NULL, username TEXT NOT NULL, machine TEXT NOT NULL,
  ipaddress TEXT NOT NULL, INDEX (dbid));
```

**Use modified name** (`UseModifiedName`): log the final user name (after
plugins like Username Modification) instead of the name typed by the user.
