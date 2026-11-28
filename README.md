# LUMOS-App-People

Contacts and favorites directory application for [LUMOS](https://github.com/Open-System-Query/LUMOS).

[![License: GPL-3.0-only](https://img.shields.io/badge/License-GPL--3.0--only-blue.svg)](LICENSE)

<p>
  <img src="docs/media/preview.png" alt="LUMOS People" width="280" />
</p>

---

## Features

- Create, edit, search, favorite, and delete contacts with phone, email, and notes fields.
- Alphabetical directory view with Favorites filtering.
- Persists contacts locally in plain-text configuration storage.

## Manifest

| Field | Value |
| --- | --- |
| **App ID** | `people` |
| **Category** | Social |
| **Permissions** | `storage.files` |
| **SDK Services** | `Display` |

## Storage

- `/data/lumos/contacts.cfg`: saved contacts and favorites

## Building

Built independently against `LUMOS.Sdk` and packaged as a `.lumos` app:

```sh
# Standalone check
dotnet build Source/LUMOS.App.People/LUMOS.App.People.csproj -c Release

# Package and install over USB
ldb pack . ./people.lumos
ldb install ./people.lumos
```

## License

GPL-3.0-only. See [LICENSE](LICENSE).
