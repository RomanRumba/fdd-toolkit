---
name: external-system
description: Connects the FDD Toolkit to an issue tracker (Azure DevOps, GitHub Issues or Jira) - how features map to the tracker's items and fields, and how statuses translate - and checks that sync works. Use when someone wants to sync features to an external tracker, change the mapping, or asks why an item did not sync. Edit the mapping section below to fit your tracker.
---

# Syncing with an external tracker

The toolkit keeps an external tracker in step with its features. **You never call the tracker yourself**: you
set the mapping, and the **fdd** server makes the calls with credentials it keeps encrypted. Sync is one way, from
the toolkit to the tracker, unless the project setting `sync.winner` is `external`; then the toolkit pushes
nothing and the tracker is the source of truth.

## 1. The connection

Call `list_connections`. If the tracker is not there, the user adds it **in a terminal**, never through you, so
the token never passes through the conversation:

```
fdd key                                   (once: creates the encryption key and shows how to set it)
fdd connection add --name ado --type azure-devops --url https://dev.azure.com/<organization>
fdd connection add --name gh --type github --url https://api.github.com
fdd connection add --name jira --type jira --url https://<site>.atlassian.net --auth password --username <your email>
```

The `connection add` command asks for the personal access token at a hidden prompt. Never ask the user to paste a
token into the chat. The token needs:

- **Azure DevOps**: *Work Items: Read & write*.
- **GitHub**: a fine-grained token for the repository with *Issues: Read and write*. For GitHub Enterprise Server,
  the URL is `https://<your server>/api/v3`.
- **Jira Cloud**: an API token of an account that may create and edit issues in the project, with that account's
  email as `--username` and `--auth password`. **Jira Data Center**: a personal access token, with `--auth pat` and
  the site's own URL.

## 2. The mapping

Edit this section for your tracker; it is the source for the mapping you set.

| Toolkit | Tracker |
|---|---|
| Project | `<your Azure DevOps project>` |
| Item type | `User Story` |
| Title | `System.Title` |
| Priority (1 first) | `Microsoft.VSTS.Common.StackRank` |
| Description | `System.Description` (optional) |
| Created in the tracker from | `Accepted` |

| Toolkit status | Tracker state |
|---|---|
| Accepted | New |
| Analyzed | Approved |
| InDesign | Committed |
| InBuild | Committed |
| InReview | Committed |
| Completed | Done |
| Cancelled | Removed |

Call `set_sync_mapping` with the connection id and the mapping as a JSON object:

```json
{
  "project": "Shop",
  "workItemType": "User Story",
  "fields": { "title": "System.Title", "priority": "Microsoft.VSTS.Common.StackRank" },
  "states": { "Accepted": "New", "Analyzed": "Approved", "Completed": "Done" },
  "syncFrom": "Accepted"
}
```

Statuses left out of `states` do not change the tracker's state. Use the priority field your tracker sorts by;
Azure DevOps' *Priority* field only accepts 1 to 4.

### GitHub Issues

GitHub has fixed fields, so the mapping means something a little different:

| Mapping | GitHub |
|---|---|
| `project` | The repository, `owner/repo` |
| `workItemType` | A label every synced issue gets, e.g. `feature` |
| `fields.title` | `title` |
| `fields.description` | `body` (optional; Markdown shows as written) |
| `fields.priority` | A label prefix, e.g. `priority:` gives `priority:2` (optional) |
| `states` values | `open`, `closed`, `closed:completed` or `closed:not_planned` |

```json
{
  "project": "contoso/shop",
  "workItemType": "feature",
  "fields": { "title": "title", "priority": "priority:", "description": "body" },
  "states": { "Accepted": "open", "Completed": "closed:completed", "Cancelled": "closed:not_planned" },
  "syncFrom": "Accepted"
}
```

Labels that people add on GitHub stay; the toolkit only adds its type label and replaces its own priority label.
An issue is named `owner/repo#123`, for example when a bug report starts from it (`get_external_item`).

### Jira

| Mapping | Jira |
|---|---|
| `project` | The project key, e.g. `SHOP` |
| `workItemType` | The issue type, e.g. `Story` |
| `fields.title` | `summary` |
| `fields.description` | `description` (optional) |
| `fields.priority` | A number field for the order, e.g. `customfield_10050` (optional). Jira's own *Priority* field takes names such as High, not numbers. |
| `states` values | The names of Jira statuses, e.g. `In Progress`, `Done` |

```json
{
  "project": "SHOP",
  "workItemType": "Story",
  "fields": { "title": "summary", "description": "description" },
  "states": { "Accepted": "To Do", "InBuild": "In Progress", "Completed": "Done" },
  "syncFrom": "Accepted"
}
```

Jira changes a status only through the project's workflow: the toolkit uses the transition that leads to the mapped
status. If the workflow has none from where the issue is, `sync_now` reports the statuses it can reach; correct
`states` to match the workflow. An issue is named by its key, `SHOP-123`.

## 3. Check it

Call `sync_now`. Changes are sent when a feature reaches the *from* status and whenever its priority or status
changes. Report what was sent and any problems:

- **A failure** (wrong project, expired token): it is recorded and retried on the next change. Fix the cause: the
  mapping here, or a new token with `fdd connection secret --name <name>` in a terminal.
- **An item deleted in the tracker**: never recreated on its own. Ask the user whether to recreate it or leave it
  out of the tracker, then call `resolve_missing_external` with their answer.
