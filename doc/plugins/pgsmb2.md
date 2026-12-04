[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# pgSMB2 plugin *(new)*

GUID `10C41590-07F9-4FF2-B77B-E51E7A51206F` · Stages: gateway, notification
(from the pGina fork, successor of its pgSMB plugin)

Roaming profiles **without** Windows roaming profiles: the user's profile is
stored as a compressed **WIM image** on an SMB share. At logon it is downloaded and
unpacked, and at logoff it is packed and uploaded again. Accounts are created with
the description `pGina created pgSMB2`.

```mermaid
sequenceDiagram
    participant U as User
    participant P as pgSMB2
    participant S as SMB share
    U->>P: logon (gateway stage)
    P->>S: connect, download %f
    P->>P: unpack into the local profile (ImagexEX /APPLY)
    U->>P: logoff (notification)
    P->>P: wait until the session is gone, pack the profile (ImagexEX /CAPTURE)
    P->>S: upload %f
```

## Requirements

* `imagex.exe` (from the Windows ADK / WAIK) reachable for `ImagexEX.exe`, which
  pGina Plus installs into its folder.
* A share where every user can write their own folder.
* Enable pgSMB2 for **gateway** and **notification**, Local Machine for gateway.
* Set a [shutdown delay](../core/service-options.md#shutdown-delay) (30 to 60
  minutes), so the upload finishes before the machine shuts down.
* Windows 8 and later: disable *fast startup*:
  `reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power" /v HiberbootEnabled /t REG_DWORD /d 0 /f`

## Settings

| Setting | Default | Macro |
|---|---|---|
| SMB share (`SMBshare`) | `\\server.my.domain.com\%u` | `%s` |
| Roaming source (`RoamingSource`) | `%s\profile` | `%r` |
| File name (`Filename`) | `%u.wim` | `%f` |
| Temporary folder (`TempComp`) | `%PUBLIC%` | `%d` |
| Connect retries (`ConnectRetry`) | 3 | |
| Compressor (`Compressor`) | `imagexEX.exe` | |
| Compress / uncompress command line | `/CAPTURE` / `/APPLY` with exclusions | `%z` = local profile path |
| Home directory, home drive | `\\server...\%u`, `O:` | |
| Logon script (`ScriptPath`) | `\\server...\%u\script\login.cmd` | |
| Max. profile size (`MaxStore`, KB) | 0 = no quota | |

`%u` = user name. Per-user values can come from LDAP through the
[attribute converter](ldap.md#attribute-converter): `pgSMB_SMBshare`,
`pgSMB_Filename`, `usri4_profile`, `usri4_home_dir`, `usri4_home_dir_drive`,
`LoginScript`, `usri4_max_storage`.

## Profile quota

With a quota, `proquota.exe` runs in the user's session, shows the profile size and
warns before the limit is reached (texts in `MaxStoreText`, excluded folders in
`MaxStoreExclude`).

## When something goes wrong

* If the profile can't be downloaded, the user gets a temporary profile, the account
  is marked `pGina created pgSMB2 tmp` and nothing is uploaded at logoff, so the
  stored profile is never overwritten.
* A user can't log on again while their previous logoff is still uploading.
* Errors can be e-mailed, see [e-mail notification](../core/service-options.md#e-mail-notification).
