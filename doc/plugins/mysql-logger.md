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

## Optional features *(new in 1.1.0)*

The **Optional features...** button at the bottom of the plugin settings opens
these options. All are off by default. Restart the pGina service after changing
the connector options, because the service keeps its database connection open.

### Current MySQL connector

**Use the current MySQL connector** (`UseModernConnector`), **Require TLS and
verify the server certificate** (`VerifyServerCertificate`), **Don't check whether
the certificate was revoked** (`SkipRevocationCheck`) and **Allow retrieval
of the server's public key without TLS** (`AllowPublicKeyRetrieval`) work as in
the [MySQL plugin](mysql-auth.md#current-mysql-connector), except that the logger
doesn't quote table names. They are configured separately for each plugin. The
logger has no SSL option of its own; use the certificate verification to require
an encrypted connection.

### NULL for open sessions

**Mark open sessions with NULL instead of a zero date** (`UseNullForOpenSessions`).

By default an open session is stored with `logoutstamp = 0`. MySQL 5.7 and later
reject that zero date in their default strict mode, so no sessions are logged.
With this option open sessions have `logoutstamp = NULL`. It works with either
connector.

* Tables created from the configuration dialog while the option is on allow
  `NULL` in `logoutstamp`.
* An existing table is changed once, at the next logon:
  `ALTER TABLE <table> MODIFY logoutstamp DATETIME NULL`. The database user needs
  the `ALTER` privilege for that. Alternatively a database administrator can run
  the statement beforehand; if the table already contains zero dates, first
  relax the SQL mode of that session with `SET SESSION sql_mode = ''`.
* Sessions that were left open with a zero date are still closed normally.

Adjust reports that look for open sessions to use `logoutstamp IS NULL`. If you
turn the option off again, rows that are still open with `NULL` are not closed.
