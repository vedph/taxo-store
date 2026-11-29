# TaxoStore Developer Guide

This guide is for developers who want to run TaxoStore, seed its data, call its API, or add the TaxoStore endpoints to their own ASP.NET Core API. For the TaxoStore model (trees, nodes, mappings, features, positions, identifiers), see [README.md](README.md). TaxoStore follows the shared data service architecture described in the developer guide of the `Fusi.Api.DataServices` solution (its `DEVELOPER.md`).

- [TaxoStore Developer Guide](#taxostore-developer-guide)
  - [1. Overview](#1-overview)
    - [What It Does](#what-it-does)
    - [How It Is Meant to Be Used](#how-it-is-meant-to-be-used)
    - [Components](#components)
  - [2. Quick Start](#2-quick-start)
  - [3. Seeding Data](#3-seeding-data)
    - [The Rule: Data Are Never Overwritten](#the-rule-data-are-never-overwritten)
    - [With the CLI](#with-the-cli)
    - [Automatically, from the API](#automatically-from-the-api)
    - [What Seeding Does](#what-seeding-does)
    - [Database States](#database-states)
    - [CSV Formats](#csv-formats)
    - [Upgrading Existing Databases](#upgrading-existing-databases)
  - [4. API Endpoints](#4-api-endpoints)
    - [Status](#status)
    - [Trees and Nodes](#trees-and-nodes)
  - [5. Adding TaxoStore to Your Own API](#5-adding-taxostore-to-your-own-api)
    - [Minimal Setup](#minimal-setup)
    - [Options](#options)
    - [Binding Options from Configuration](#binding-options-from-configuration)
    - [Startup, Seeding and Logs](#startup-seeding-and-logs)
    - [Status and Health](#status-and-health)
    - [Docker](#docker)
  - [6. Using TaxoStore as a Library](#6-using-taxostore-as-a-library)
  - [7. Working on the Solution](#7-working-on-the-solution)
  - [8. Upgrading from 3.0](#8-upgrading-from-30)

## 1. Overview

### What It Does

TaxoStore stores hierarchical taxonomies (and flat lists) in PostgreSQL. Their nodes can have mappings to external resources and generic features. TaxoStore serves them through an API to browse, search and **edit** them. Unlike the other data services, TaxoStore data are meant to be edited: the seed data are only the initial content of a new store.

### How It Is Meant to Be Used

- **integrated** into another ASP.NET Core API (e.g. a Cadmus API), with `AddTaxoStoreServices`. This is the main use;
- as a **standalone API** (`TaxoStore.Api`), mostly for demo and testing. It includes JWT authentication, because the TaxoStore controllers require authenticated users;
- as a **library**, using `ITaxoStore` directly;
- via the **CLI tool** (`taxo-tool`), which creates and seeds a database from CSV files, and shows its state.

### Components

| project                     | contents                                                                                       |
| --------------------------- | ---------------------------------------------------------------------------------------------- |
| `TaxoStore.Core`            | models, `ITaxoStore`, `TaxoTreeImporter` (CSV), `TaxoStoreDatabaseInfo`                         |
| `TaxoStore.PgSql`           | PostgreSQL store (`PgSqlTaxoStore`) and `TaxoStoreSeeder` (used by both the API and the CLI)   |
| `TaxoStore.Api.Controllers` | controllers, `AddTaxoStoreServices`, `TaxoStoreServiceOptions`, `TaxoStoreStatus`              |
| `TaxoStore.Api`             | standalone API host, with authentication                                                       |
| `TaxoStore.Cli.Core`        | CLI commands (`import-store`, `info`), reusable in other tools                                 |
| `taxo-tool`                 | CLI tool                                                                                       |
| `Cadmus.*.TaxoStore.Parts`  | Cadmus parts referring to TaxoStore nodes                                                      |

## 2. Quick Start

With PostgreSQL on localhost (user and password `postgres`):

```sh
# create and seed the database "taxo" from CSV files
taxo-tool import-store trees.csv nodes.csv -d taxo

# check it
taxo-tool info -d taxo
```

Or let the API create it: put `trees.csv` and `nodes.csv` (optionally also `mappings.csv` and `features.csv`) into `wwwroot/taxo` of your API, and start it.

## 3. Seeding Data

### The Rule: Data Are Never Overwritten

Because users edit TaxoStore data, seeding follows a stricter rule than in the other data services:

- a **missing** database is created and seeded from the seed sources. If there are no sources, it is created empty;
- a database whose **seeding did not complete** (e.g. the container was stopped while importing) is cleared and reseeded. Its data come only from the failed seeding, so nothing is lost;
- a **ready** database is **never** reseeded or cleared by the API, even when it is empty, because it may have been emptied on purpose. This includes databases created by previous versions;
- a database which exists but has **other tables, and no TaxoStore tables**, is never changed. Initialization fails with an explicit message, e.g. when the connection string points to the wrong database. If it has no tables at all (a failed creation), the schema is created in it.

The only way to replace the data of a ready database is the CLI `--force` option, which removes **all** its data, including edits.

### With the CLI

```sh
taxo-tool import-store <TREES_CSV> <NODES_CSV> -d <DATABASE> [-m <MAPPINGS_CSV>] [-f <FEATURES_CSV>] [-c <TEMPLATE>] [--force]
taxo-tool info -d <DATABASE> [-c <TEMPLATE>]
```

`import` is an alias of `import-store`.

| option             | meaning                                                                                                     |
| ------------------ | ----------------------------------------------------------------------------------------------------------- |
| `TREES_CSV`        | the trees CSV file                                                                                          |
| `NODES_CSV`        | the nodes CSV file                                                                                          |
| `-d`, `--database` | the database name (required)                                                                                |
| `-m`, `--mappings` | the optional node mappings CSV file                                                                         |
| `-f`, `--features` | the optional node features CSV file                                                                         |
| `-c`, `--connection` | the PostgreSQL connection string template, with `{0}` for the database name. The default is `ConnectionStrings:TaxoStore` in the tool's `appsettings.json` (or `appsettings.local.json`, or the `ConnectionStrings__TaxoStore` environment variable) |
| `--force`          | replace the data of a ready database. **All its data, including edits, are removed**                       |

- `import-store` uses the same seeder as the API. A missing database is created and seeded, and an interrupted seeding is repeated. A ready database is left untouched (exit code 0), unless you add `--force`.
- `info` shows the database state, counts and seed metadata, without changing anything. It returns 0 when ready and 3 when not.

Example `appsettings.json` next to `taxo-tool`:

```json
{
  "ConnectionStrings": {
    "TaxoStore": "Server=localhost;Database={0};User Id=postgres;Password=postgres;Include Error Detail=True"
  }
}
```

Examples:

```sh
taxo-tool import-store wwwroot/taxo/trees.csv wwwroot/taxo/nodes.csv -d taxo
taxo-tool import-store wwwroot/taxo/trees.csv wwwroot/taxo/nodes.csv -m wwwroot/taxo/mappings.csv -f wwwroot/taxo/features.csv -d taxo
taxo-tool info -d taxo
```

The tool logs to `taxo-log-*.txt` in its folder.

### Automatically, from the API

When the API starts, it checks the database in the background, following [the rule](#the-rule-data-are-never-overwritten). When the database is ready, its schema is also upgraded if needed. The API serves requests right away; TaxoStore endpoints return 503 until the data are ready.

The seed sources are `SeedTreeSource`, `SeedNodeSource`, `SeedMappingSource` and `SeedFeatureSource`. When they are not set, `AddTaxoStoreServices` uses these files, if they exist:

- `wwwroot/taxo/trees.csv`
- `wwwroot/taxo/nodes.csv`
- `wwwroot/taxo/mappings.csv` (optional)
- `wwwroot/taxo/features.csv` (optional)

If a configured seed file is missing, the API stays "unavailable", and explains why in its log and status. The same happens when an interrupted seeding cannot be repeated because no sources are configured.

### What Seeding Does

1. **Create** the database from `TaxoStore.PgSql/Assets/Schema.pgsql`, or **clear** the data of an interrupted seeding (trees, nodes, mappings, features).
2. **Mark it as started**, by writing `seed_started`, `source` and `version` into the `meta` table.
3. **Import** the CSV files with `TaxoTreeImporter`, if trees and nodes are both configured. Filtered labels and values are generated when not provided.
4. **Mark it as completed**, by writing `seed_completed` as the last step. This is done also when there is nothing to import, so an empty new store is ready.

### Database States

| state        | meaning                                                                                    | what happens at startup                                  |
| ------------ | ------------------------------------------------------------------------------------------ | -------------------------------------------------------- |
| `Missing`    | no database                                                                                | created and seeded (or created empty)                    |
| `Incomplete` | seeding started and did not complete; or a database without TaxoStore tables              | cleared and reseeded; schema created if it has no tables; never changed if it has other tables |
| `Legacy`     | created by TaxoStore 3.0 or earlier, without seed metadata                                 | used as is (schema upgraded)                             |
| `Ready`      | created and seeded                                                                         | used as is (schema upgraded)                             |

### CSV Formats

Each tree is implicitly numbered with an ordinal when importing it, which makes it easier to refer nodes to it: the first imported tree is 1, the second 2, and so forth.


- 📁 `trees.csv`:

```csv
id,name,note,flat
products,Products,"Product taxonomy",
categories,Categories,"Category hierarchy",
colors,Colors,"A flat list of colors",true
```

- 📁 `nodes.csv`:

```csv
tree_n,parent_key,key,label,filtered_label,note
1,,electronics,Electronics,electronics,
1,electronics,computers,Computers,computers,"Desktops, laptops, and servers"
1,electronics,phones,Mobile Phones,mobile phones,
2,,food,Food & Beverages,food beverages,
3,,red,Red,red,
```

- 📁 `mappings.csv` (optional):

```csv
tree_n,node_key,scope,target,label,filtered_label
1,computers,wikidata,Q68,computer,
1,computers,getty,300212998,computers,
1,computers,alias,it,Calcolatóri,calcolatori
3,red,getty,300126225,red (color),
```

- 📁 `features.csv` (optional):

```csv
tree_n,node_key,name,value,filtered_value
1,computers,status,draft,
1,phones,brand,Nokia,
1,phones,brand,Motorola,
1,phones,since,1973,
3,red,obsolete,,
```

Fields in `trees.csv`:

- `id`: unique tree identifier (key), used to reference the tree externally.
- `name`: human-friendly display name for the tree.
- `note`: optional descriptive note about the tree.
- `flat`: optional column; `true`, `1`, `yes` or `y` (case-insensitive) for a flat tree, anything else (or empty) for a hierarchical tree. Nodes of a flat tree must have an empty `parent_key`.

Fields in `nodes.csv`:

- `tree_n`: tree number (1-based index from trees.csv).
- `parent_key`: key of the parent node (empty for root nodes).
- `key`: unique identifier within the tree.
- `label`: display label.
- `filtered_label`: searchable label (auto-generated if empty).
- `note`: optional note (the column itself can be omitted). Like any other field, it must be wrapped in double quotes when it includes the delimiter, quotes (escaped by doubling them) or line breaks.

Fields in `mappings.csv`:

- `tree_n`: tree number (1-based index from trees.csv) of the mapped node.
- `node_key`: key of the mapped node. The node must be found in `nodes.csv`.
- `scope`: the scope of the target (e.g. `viaf`).
- `target`: the target ID.
- `label`: optional human-friendly label of the target.
- `filtered_label`: optional searchable label of the target (auto-generated from `label` if empty). The column itself can be omitted.

Fields in `features.csv`:

- `tree_n`: tree number (1-based index from trees.csv) of the node.
- `node_key`: key of the node. The node must be found in `nodes.csv`.
- `name`: the feature name (required).
- `value`: the feature value (can be empty).
- `filtered_value`: optional searchable value (auto-generated from `value` if empty, keeping digits). The column itself can be omitted.

Features are imported in their order, which is preserved for each node.

### Upgrading Existing Databases


Flat trees and node mappings require a `flat` column in table `tree` and a new `node_mapping` table; mapping filtered labels require a `label_ix` column in `node_mapping`; node features require a new `node_feature` table, and replace the `flags` column of table `node`. When the store is initialized on a database which already exists, it runs an idempotent upgrade script which adds them when missing, leaving existing data untouched (existing trees are not flat, nodes have no mappings nor features, and the filtered label of existing mappings is copied from their label), except for node **flags, which are dropped** without being converted into features. So, no manual migration is required; the database user must just be allowed to alter the schema. Since 3.1.0, the upgrade also adds the `meta` table with the seed metadata (it stays empty for databases created by previous versions, which are therefore in the `Legacy` state). Should you prefer to upgrade the database by yourself, this is the script:

```sql
ALTER TABLE tree ADD COLUMN IF NOT EXISTS flat BOOLEAN NOT NULL DEFAULT FALSE;

CREATE TABLE IF NOT EXISTS node_mapping (
    node_id INT NOT NULL REFERENCES node(id) ON DELETE CASCADE,
    scope   VARCHAR(100) NOT NULL,
    target  VARCHAR(500) NOT NULL,
    label   VARCHAR(500),
    CONSTRAINT pk_node_mapping PRIMARY KEY (node_id, scope, target)
);

CREATE INDEX IF NOT EXISTS idx_node_mapping_scope_target ON node_mapping(scope, target);

ALTER TABLE node_mapping ADD COLUMN IF NOT EXISTS label_ix VARCHAR(500);
UPDATE node_mapping SET label_ix = label WHERE label_ix IS NULL AND label IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_node_mapping_label_ix_trgm ON node_mapping USING gin(label_ix gin_trgm_ops);

CREATE TABLE IF NOT EXISTS node_feature (
    id       SERIAL PRIMARY KEY,
    node_id  INT NOT NULL REFERENCES node(id) ON DELETE CASCADE,
    name     VARCHAR(50) NOT NULL,
    value    VARCHAR(500) NOT NULL DEFAULT '',
    value_ix VARCHAR(500) NOT NULL DEFAULT '',
    CONSTRAINT chk_node_feature_name CHECK (name <> '')
);

CREATE INDEX IF NOT EXISTS idx_node_feature_node_name ON node_feature(node_id, name);
CREATE INDEX IF NOT EXISTS idx_node_feature_name_value_ix ON node_feature(name, value_ix) INCLUDE (node_id);
CREATE INDEX IF NOT EXISTS idx_node_feature_value_ix_trgm ON node_feature USING gin(value_ix gin_trgm_ops);

ALTER TABLE node DROP COLUMN IF EXISTS flags;

CREATE TABLE IF NOT EXISTS meta (
    name  VARCHAR(100) PRIMARY KEY,
    value VARCHAR(1000) NOT NULL
);
```


## 4. API Endpoints

All the endpoints are under `api/taxostore`. The tree and node endpoints return `503` with problem details while data are not ready (with a `Retry-After` header while initializing or seeding).

### Status

`GET api/taxostore/status` always works, and does not require authentication:

```json
{
  "name": "TaxoStore",
  "state": "Ready",
  "message": "Database created at 2026-11-29T09:48:16.4630889Z",
  "since": "2026-11-29T09:48:16.51Z",
  "metadata": {
    "trees": "5",
    "nodes": "507",
    "seed_started": "2026-11-29T09:48:15.9921000Z",
    "seed_completed": "2026-11-29T09:48:16.4630889Z",
    "source": "trees=/app/wwwroot/taxo/trees.csv, nodes=/app/wwwroot/taxo/nodes.csv",
    "version": "3.1.0"
  },
  "isReady": true
}
```

The state is one of `Initializing`, `Seeding`, `Ready`, `Unavailable`, `Failed`.

### Trees and Nodes

Tree and node endpoints require an authenticated user (`[Authorize]`). Their responses are 503 while data are not ready, after authentication.


Once integrated, the following endpoints become available:

- **Tree Endpoints** (via `TaxoTreeController`):
  - `GET /api/taxostore/trees/{id}` - Get a tree by its ID (string key).
  - `GET /api/taxostore/trees` - Get paginated trees with filtering (query params: pageNumber, pageSize, name).
  - `POST /api/taxostore/trees` - Create or update a tree (body: TreeBindingModel with id, name, note, flat). Returns 201 with the tree ID in the body; 400 if the tree is invalid (e.g. set as flat while it has non-root nodes).
  - `DELETE /api/taxostore/trees/{id}` - Delete a tree by its ID (string key).

- **Node Endpoints** (via `TaxoNodeController`):
  - `GET /api/taxostore/nodes/{id}` - Get a node by its numeric ID (query params: includeMappings, includeFeatures). Returns `PositionedNodeModel` with X/Y/HasChildren.
  - `GET /api/taxostore/nodes/tree/{treeId}/key/{key}` - Get a node by tree ID (string) and node key (string) (query params: includeMappings, includeFeatures). Returns `PositionedNodeModel` with X/Y/HasChildren.
  - `GET /api/taxostore/nodes` - Get paginated nodes with filtering (query params: pageNumber, pageSize, treeId, parentId, isRoot, key, parentKey, ancestorKey, filteredLabel, filteredMappingLabel, matchDescendants, features, featureMatchMode, isLeaf, mappingScope, mappingTarget, includePosition, includeMappings, includeFeatures). Notes:
    - `pageSize`=0 disables paging and returns all the matching nodes.
    - `key`, `parentKey`, `filteredLabel`, `filteredMappingLabel` match any part of the corresponding value (case-insensitive; `%` and `_` are matched literally).
    - `ancestorKey` is the exact key of an ancestor node: only its descendants (at any depth) are matched.
    - `filteredMappingLabel` matches the filtered label of any mapping of the node. When `filteredLabel` is also set, the two are combined with OR (the node's own filtered label or any of its mapping filtered labels).
    - `matchDescendants`: when true with `filteredLabel`, `filteredMappingLabel` and/or `features`, a node matches also when any of its descendants matches these criteria. Each matching descendant must match all of them by itself: e.g. a descendant matching the label and another one matching the features do not make their ancestor match. The other criteria (e.g. `parentId`, `isRoot`, `isLeaf`) still apply to the returned nodes themselves. This is used to browse a filtered tree level by level, without hiding nodes whose descendants match.
    - `features` is a feature criterion, repeated for each criterion (max 20), with syntax `name` (the node has a feature with that name, whatever its value), `name=value` (the feature filtered value is equal to value), or `name~value` (the feature filtered value contains value, case-insensitive); e.g. `features=status=draft&features=color~red`. The first `=` or `~` separates the name from the value; invalid criteria (empty, or without name) are ignored. Names are matched exactly (case-sensitive). `featureMatchMode` is `all` (default: each criterion matched by a feature of the node), `any` (at least one criterion matched), or `none` (no criterion matched).
    - `mappingScope`, `mappingTarget` match the exact scope and/or target of a mapping of the node (case-sensitive). When both are specified, they must be matched by the same mapping.
  - `GET /api/taxostore/nodes/roots/{treeId}` - Get root nodes of a tree (query params: pageNumber, pageSize, includePosition, includeMappings, includeFeatures).
  - `GET /api/taxostore/nodes/{id}/haschildren` - Check if a node has children (returns boolean).
  - `GET /api/taxostore/nodes/{id}/children` - Get child nodes of a parent node (query params: includePosition, includeMappings, includeFeatures).
  - `GET /api/taxostore/nodes/{id}/descendants` - Get all descendant nodes of a node, in depth-first order with siblings sorted by key (query params: includePosition, includeMappings, includeFeatures).
  - `GET /api/taxostore/nodes/{id}/ancestors` - Get all ancestor nodes of a node (query params: includePosition, includeMappings, includeFeatures).
  - `GET /api/taxostore/nodes/{id}/path` - Get the path from the root to a node, with the page number of each step (query params: pageSize).
  - `POST /api/taxostore/nodes` - Create or update a node (body: NodeBindingModel with id, parentId, treeId, key, label, filteredLabel, note, mappings, features). Returns 201 with the node ID in the body; 400 if the node is invalid (e.g. missing tree or parent, parent in another tree, parent creating a cycle, parent in a flat tree, duplicate mappings, invalid features); when `mappings` is null or omitted the node's mappings are left untouched, else they replace all the node's mappings (an empty array removes them), and the same holds for `features`; 409 if its key is already used in the same tree.
  - `POST /api/taxostore/nodes/batch` - Bulk create or update nodes (body: array of NodeBindingModel), in a single transaction: if any node is invalid, no node is saved.
  - `DELETE /api/taxostore/nodes/{id}` - Delete a node by its numeric ID.
  - `DELETE /api/taxostore/nodes` - Clear all data from the store.

> The `includePosition` query parameter (boolean, default `false`) controls whether X (sibling position), Y (depth), and HasChildren values are computed and included in the response. Set to `true` when position data is needed for visualization; omit or set to `false` for better performance when only node data is required.
>
> The `includeMappings` query parameter (boolean, default `false`) controls whether the [mappings](README.md#node-mappings) of each node are fetched and included in the response.
>
> The `includeFeatures` query parameter (boolean, default `false`) controls whether the [features](README.md#node-features) of each node are fetched and included in the response.

Example of a node with mappings and features, as posted to `POST /api/taxostore/nodes`:

```json
{
  "id": 0,
  "treeId": "people",
  "key": "dante",
  "label": "Dante Alighieri",
  "mappings": [
    { "scope": "viaf", "target": "97105654", "label": "Dante Alighieri, 1265-1321" },
    { "scope": "wikidata", "target": "Q1067" },
    { "scope": "alias", "target": "1", "label": "Durante degli Alighièri", "filteredLabel": "durante degli alighieri" }
  ],
  "features": [
    { "name": "born", "value": "1265", "filteredValue": "1265" },
    { "name": "son", "value": "Iacopo", "filteredValue": "iacopo" },
    { "name": "son", "value": "Pietro", "filteredValue": "pietro" },
    { "name": "verified" }
  ]
}
```

Example of a query for the nodes having a `son` feature whose value includes `pietr`, and no `obsolete` feature (two queries, as the match mode applies to all criteria):

```txt
GET /api/taxostore/nodes?treeId=people&features=son~pietr
GET /api/taxostore/nodes?treeId=people&features=obsolete&featureMatchMode=none
```


## 5. Adding TaxoStore to Your Own API

### Minimal Setup

Reference `TaxoStore.Api.Controllers` (it brings in `TaxoStore.Core` and `TaxoStore.PgSql`). Your API must implement authentication, because the TaxoStore tree and node controllers require authenticated users. Then, in `Program.cs`:

```cs
using TaxoStore.Api.Controllers.Services;

builder.Services.AddTaxoStoreServices(builder.Configuration);
// ...
app.MapControllers();   // TaxoStore endpoints are under api/taxostore
```

`AddTaxoStoreServices` registers:

- `TaxoStoreServiceOptions`;
- the store (`ITaxoStore`, a thread-safe PostgreSQL singleton);
- the seeder (`TaxoStoreSeeder`);
- the status (`TaxoStoreStatus`, also as `DataServiceStatus`);
- the health check `taxostore`;
- the background service which initializes the database, unless `EnableAutoInitialization` is false;
- the TaxoStore controllers, as an application part. You no longer need `AddApplicationPart(typeof(TaxoTreeController).Assembly)`, but it is harmless.

Calling it more than once has no further effect.

You can also configure the options in code:

```cs
builder.Services.AddTaxoStoreServices(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("TaxoStore");
    options.SeedTreeSource = Path.Combine(builder.Environment.ContentRootPath, "Data", "trees.csv");
    options.SeedNodeSource = Path.Combine(builder.Environment.ContentRootPath, "Data", "nodes.csv");
    options.StopOnInitializationFailure = false;
});
```

### Options

| option                            | default                    | meaning                                                                                 |
| --------------------------------- | -------------------------- | --------------------------------------------------------------------------------------- |
| `ConnectionString`                | local `taxo` database      | PostgreSQL connection string, including the database name                               |
| `SeedTreeSource`                  | `wwwroot/taxo/trees.csv`   | trees CSV for seeding a new database (used if the file exists)                          |
| `SeedNodeSource`                  | `wwwroot/taxo/nodes.csv`   | nodes CSV                                                                               |
| `SeedMappingSource`               | `wwwroot/taxo/mappings.csv`| optional node mappings CSV                                                              |
| `SeedFeatureSource`               | `wwwroot/taxo/features.csv`| optional node features CSV                                                              |
| `EnableAutoInitialization`        | true                       | check, create and seed the database at startup. When false, the data are assumed ready |
| `InitializationDelaySeconds`      | 0                          | delay before initialization                                                             |
| `InitializationRetryCount`        | 10                         | attempts to reach the database (transient errors only)                                  |
| `InitializationRetryDelaySeconds` | 3                          | delay between attempts                                                                  |
| `StopOnInitializationFailure`     | true                       | stop the host when initialization fails                                                 |

### Binding Options from Configuration

`AddTaxoStoreServices(IConfiguration)` binds the `TaxoStore` section, using `ConnectionStrings:TaxoStore` when the section has no `ConnectionString`. An optional delegate can further change the options after binding.

```json
{
  "ConnectionStrings": {
    "TaxoStore": "Server=localhost;Database=taxo;User Id=postgres;Password=postgres;Include Error Detail=True"
  },
  "TaxoStore": {
    "StopOnInitializationFailure": false
  }
}
```

Every setting can be overridden by environment variables, e.g. `ConnectionStrings__TaxoStore`, `TaxoStore__SeedTreeSource`.

In a host integrating several data services, set `StopOnInitializationFailure` to `false`. A TaxoStore failure is then logged and reported by its status and health check, and its endpoints return 503, without stopping the host.

### Startup, Seeding and Logs

Initialization runs in the background, so the host starts serving at once. Each step is logged with the `TaxoStore:` prefix (category `Fusi.Api.DataServices.DataInitialization.TaxoStore`). `PgSqlTaxoStore` logs the database creation and seeding details. Connection strings are always logged without their password:

```txt
[INF] TaxoStore: initialization started (PostgreSQL host=db;database=taxo;username=postgres;password=***; source: trees=/app/wwwroot/taxo/trees.csv, nodes=/app/wwwroot/taxo/nodes.csv)
[WRN] TaxoStore: data store not reachable (attempt 1/10): ... Retrying in 3s...
[INF] TaxoStore: checking data...
[INF] TaxoStore: data not ready: database taxo not found
[INF] TaxoStore: seeding started
[INF] Creating TaxoStore database taxo (Host=db;Port=5432;Database=taxo)
[INF] Seeding TaxoStore database taxo from trees=..., nodes=...
[INF] TaxoStore database taxo seeded with 507 nodes
[INF] TaxoStore: seeding completed in 00:00:02.1; data ready (..., trees=5, nodes=507)
```

At later starts, the API logs `TaxoStore: data ready (...)`.

If a new database is created without seed data, a warning explains why (no sources, or only one of trees and nodes). A misconfigured connection string pointing to another service's database is reported as "not a TaxoStore database", and that database is not changed.

### Status and Health

- `GET api/taxostore/status`: the TaxoStore status. It does not require authentication.
- Health check `taxostore`: Healthy when ready; Degraded while initializing or seeding (HTTP 200 by default); Unhealthy when unavailable or failed (503). The standalone API maps it to `/health`.
- In code, inject `TaxoStoreStatus`, e.g. `await taxoStatus.WaitUntilReadyAsync(cancel)`.

### Docker

Mount the seed CSV files, if any, at `wwwroot/taxo` (or set the `TaxoStore__Seed...Source` variables), and persist the PostgreSQL data in a volume:

```yml
services:
  taxo-db:
    image: postgres:18
    environment:
      POSTGRES_PASSWORD: postgres
    volumes:
      - taxo-pg:/var/lib/postgresql
  my-api:
    image: my-api
    depends_on: [taxo-db]
    environment:
      ConnectionStrings__TaxoStore: "Host=taxo-db;Username=postgres;Password=postgres;Database=taxo"
    volumes:
      - ./taxo-seed:/app/wwwroot/taxo:ro
volumes:
  taxo-pg:
```

There is no need for `InitializationDelaySeconds`: retries handle a database that is still starting.

## 6. Using TaxoStore as a Library

```cs
using PgSqlTaxoStore store = new(new TaxoStoreOptions
{
    Source = "Server=localhost;Database=taxo;User Id=postgres;Password=postgres",
    // seed sources for a new database (optional)
    SeedTreeSource = "trees.csv",
    SeedNodeSource = "nodes.csv"
}, logger);

// initialized lazily on first access, following the same rule as the API
TaxoTree? tree = await store.GetTreeAsync("fruits");

TaxoStoreDatabaseInfo info = await store.GetInfoAsync();   // read-only
await store.SeedAsync(replace: true);                      // replace all data (explicit)
```

`SeedAsync` without `replace` seeds a missing or incomplete database, and throws `InvalidOperationException` for a ready one.

## 7. Working on the Solution

- **Build**: `dotnet build TaxoStore.slnx`. In Debug, internal dependencies are project references. In Release, they are packages, so pack them in dependency order (`buildnpub.ps1` does it).
- **Test**: `dotnet test --solution TaxoStore.slnx` (xUnit v3, Microsoft Testing Platform). The PostgreSQL tests need a local server (user and password `postgres`), and create and drop their own `taxo-store-test*` databases.
- **Versioning**: the version of all the projects and of the internal packages is set only in [Directory.Build.props](Directory.Build.props) (`TaxoStoreVersion`). Package versions are managed centrally in [Directory.Packages.props](Directory.Packages.props).
- **Packages**: `.\buildnpub.ps1 -Pack` (add `-PushLocal` for the local feed, `-PushNuGet` for NuGet.org).

## 8. Upgrading from 3.0

- **Registration**: `AddTaxoStoreServices(configuration)` replaces reading each setting by hand. `AddApplicationPart` is no longer required.
- **Options**: `TaxoStoreServiceOptions` derives from `DataInitializationOptions`. `EnableAutoInitialization` and `InitializationDelaySeconds` are unchanged. `InitializationRetryCount`, `InitializationRetryDelaySeconds` and `StopOnInitializationFailure` are new.
- **Behavior**: TaxoStore endpoints return 503 while the database is not ready, instead of waiting for the initialization. `GET api/taxostore/status` and the `taxostore` health check are new. An interrupted seeding is now detected and repeated.
- **Databases**: existing databases are used as they are (`Legacy`), and get a new `meta` table from the schema upgrade.
- **CLI**: `import-store` leaves a ready database untouched, as before, and repeats an interrupted seeding. The new `--force` option replaces its data, and the new `info` command shows its state.
- **API changes**: `ITaxoStore` has the new `GetInfoAsync` and `SeedAsync` methods. `TaxoStoreInitializationService` was removed, replaced by the shared initialization service.
