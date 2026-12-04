[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# MySQL plugin

GUID `A89DF410-53CA-4FE1-A6CA-4479B841CA19` · Stages: authentication,
authorization, gateway

Uses a MySQL database as the account database.

## Server

Host, port (3306), SSL, user, password (stored encrypted), database.

## User table

Table `users` with configurable columns: user name (`user_name`), hash method
(`hash_method`), password hash (`password`), primary key (`user_id`).

Supported hash methods (value of the hash method column, upper case): `NONE`, `MD5`, `SMD5`,
`SHA1`, `SSHA1`, `SHA256`, `SSHA256`, `SHA384`, `SSHA384`, `SHA512`, `SSHA512`.
Salted hashes have the salt appended to the hash. Hash encoding: hex or Base64.

Example:

```sql
CREATE TABLE users (
  user_id INT AUTO_INCREMENT PRIMARY KEY,
  user_name VARCHAR(128) NOT NULL UNIQUE,
  hash_method VARCHAR(16) NOT NULL,
  password TEXT NOT NULL
);
INSERT INTO users (user_name, hash_method, password)
  VALUES ('jdoe', 'SHA1', SHA1('secret'));   -- hex encoding
```

## Groups

Tables `groups` (`group_id`, `group_name`) and `usergroup` (`user_id`, `group_id`);
all names are configurable.

* **Authorization:** ordered rules *member of / not member of / always → allow /
  deny*, optionally only for users authenticated by MySQL (`AuthzRequireMySqlAuth`).
* **Gateway:** rules *member of / not member of / always → add to local group*.
* **Prevent logon on server error** (`PreventLogonOnServerError`): what the gateway
  does if MySQL can't be reached.
