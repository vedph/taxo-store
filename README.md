# TaxoStore

A simple tree store mainly designed for hierarchical taxonomies, implemented with PostgreSQL and served through an ASP.NET Core Web API.

## Overview

This solution contains a very simple store for node trees, backed by a PostgreSQL database. It allows you to create, read, update, and delete nodes in a tree structure. The store is then wrapped in an ASP.NET Core Web API for easy access.

The **tree** is just a named tree with a string ID (key), a human-friendly name, an optional note, and a `flat` flag. A flat tree is just a list: all its nodes are root nodes (see [Flat Trees](#flat-trees)).

The **node** is a simple structure with:

- a numeric ID and parent ID.
- a string tree ID (referencing the tree's key).
- a human-friendly ID string (key) that is unique only within its tree.
- a human-friendly label string and its searchable (filtered) counterpart.
- an optional note.
- any number of optional **mappings** to equivalent entities in external resources (see [Node Mappings](#node-mappings)).
- any number of optional **features**, i.e. generic name=value attributes (see [Node Features](#node-features)).

![database schema](db.png)

### Flat Trees

A tree can be marked as _flat_ to tell that it is just a list of root-level nodes, with no hierarchy. Internally nothing changes, because a flat tree is still a tree whose nodes happen to have no parent; the flag is mainly a hint for frontends, which can render such trees as plain lists.

The store enforces this constraint:

- a node cannot be saved with a parent in a flat tree.
- a tree cannot be set as flat while it has non-root nodes.

In both cases the store throws an `ArgumentException`, which the API maps to a 400 response.

### Node Mappings

Each node can be mapped to any number of external identifiers. The purpose is to map the entity represented by the node to its equivalents in popular external authority lists, such as VIAF, geographical gazetteers, Biblissima+, Getty, etc. This way, you can build a "facade" taxonomy where each node carries the mappings to all the relevant authority lists: mappings are specified once when entering the node, and then used for integration and alignment with those lists.

A mapping has:

- `scope` (max 100 characters): the external resource the target belongs to. For instance, if the target is a VIAF record ID, which is just a number, a scope equal to `viaf` tells which resource that number refers to.
- `target` (max 500 characters): the ID of the equivalent entity in that resource, e.g. the VIAF ID.
- `label` (max 500 characters, optional): a human-friendly label for the target.
- `filteredLabel` (max 500 characters, optional): the searchable (filtered) counterpart of `label`, built with the same criteria used for the node's filtered label. When not set, the store falls back to `label`; the CSV importer generates it from `label` when empty.

Mapping labels are also useful to store **aliases** of the node's label (e.g. `Federigo` for `Federico`), possibly with a dedicated scope: as mapping filtered labels can be searched together with the node's filtered label, a lookup can find the node either via its label or via any of its aliases.

A mapping is identified by its node, scope and target (the primary key of table `node_mapping`), so the same node cannot have the same target in the same scope more than once, while different nodes can be mapped to the same target.

Mappings are read and written together with their node:

- **reading**: all the methods and endpoints returning nodes have an `includeMappings` option, false by default, so that mappings are fetched only when requested (with a single additional query, whatever the number of nodes). When not requested, the node's `mappings` are null; when requested, they are an array, empty if the node has no mappings, sorted by scope and target.
- **writing**: when saving a node, a null (or omitted) `mappings` property leaves the mappings of that node untouched; any other value replaces them all, so that an empty array removes all the mappings of the node. This means that you can safely read a node without its mappings, edit it and save it back without losing them.
- **searching**: nodes can be filtered by the exact scope and/or target of their mappings (`mappingScope`, `mappingTarget`), e.g. to find the node mapped to a given VIAF ID; and by any part of the filtered label of any of their mappings (`filteredMappingLabel`). When both `filteredLabel` and `filteredMappingLabel` are set, they are combined with **OR**: a node matches when either its own filtered label or the filtered label of any of its mappings matches. So, a lookup typically sets both to the same text, to find nodes via their labels or their aliases.
- deleting a node also deletes its mappings.

### Node Features

Besides its fixed properties, each node can have any number of **features**, i.e. generic name=value pairs used to attach any attribute to it, whatever its nature: e.g. a status (`status`=`draft`), a year (`born`=`384 BC`), a color, a category, etc. Features are designed to be generic and unpredictable: the store does not define any feature name, which is up to consumer code.

A feature has:

- `name` (max 50 characters): the feature name. It cannot be empty, nor include `=` or `~`, which are reserved for the [search syntax](#available-api-endpoints).
- `value` (max 500 characters): the feature value. It can be empty, so that a feature can also be used as a boolean marker, whose presence is all what matters (e.g. `obsolete`). This replaces the flags of previous versions.
- `filteredValue` (max 500 characters, optional): the searchable ("index") counterpart of `value`, built with the same criteria used for the node's filtered label, except that **digits are kept**, as values often are numbers or codes. When not set, the store falls back to `value`; the CSV importer generates it from `value` when empty.

A node can have **more features with the same name**, e.g. `son`=`Mark` and `son`=`Jane` for the two sons of a person, or more `color` features for a multi-colored fruit. So, features have no natural key: in table `node_feature` they just have a surrogate numeric ID, which also preserves their order.

Features are read and written together with their node, exactly like [mappings](#node-mappings):

- **reading**: all the methods and endpoints returning nodes have an `includeFeatures` option, false by default, so that features are fetched only when requested (with a single additional query, whatever the number of nodes). When not requested, the node's `features` are null; when requested, they are an array, empty if the node has no features, in their insertion order.
- **writing**: when saving a node, a null (or omitted) `features` property leaves the features of that node untouched; any other value replaces them all, so that an empty array removes all the features of the node.
- **searching**: nodes can be filtered by any number of feature criteria (`features`), each matched by any feature of the node having its exact name (case-sensitive) and, optionally, its value. The value is compared with the feature's filtered value, either as a whole (case-sensitive, so it should be filtered like stored values) or as any part of it (case-insensitive). Criteria are combined according to `featureMatchMode`: `all` (default: each criterion must be matched, possibly by different features), `any` (at least one), or `none` (no criterion must be matched). As for labels, `matchDescendants` also includes the nodes having any descendant matching the features (with `none`, any descendant having none of them).
- deleting a node also deletes its features.

The searches are backed by dedicated indexes: a B-tree on `(name, value_ix)` for name-only and exact value matches, a trigram index on `value_ix` for partial value matches, and a B-tree on `(node_id, name)` used when checking the features of candidate nodes and when loading them.

### Computed Position Properties

For tree visualization and navigation purposes, the API can compute and return additional properties:

- **Y (depth)**: The depth level of a node in the tree hierarchy (1-based). Root nodes have Y=1, their children have Y=2, and so on.
- **X (sibling position)**: The position of a node among its siblings (1-based), ordered alphabetically by key. The first sibling has X=1, the second X=2, etc.
- **HasChildren**: A boolean indicating whether the node has any children.

These properties are **computed at runtime**, not stored in the database (for any set of nodes, they are got with a single query). This design choice avoids the overhead of maintaining these values during tree mutations (inserts, updates, deletes, moves), which would be particularly problematic with concurrent updates. Instead, the values are calculated on-demand when requested.

- **Single-node endpoints** (`GET /api/taxostore/nodes/{id}` and `GET /api/taxostore/nodes/tree/{treeId}/key/{key}`) always return the positioned model with X, Y, and HasChildren values.
- **Bulk endpoints** (children, descendants, ancestors, filtered queries) accept an optional `includePosition` query parameter. When set to `true`, X, Y, and HasChildren values are computed and included; otherwise they are omitted for better performance.

So, the node data essentially consists only in its identity and the corresponding human-friendly label, plus an optional note, its mappings, and any number of generic features. This is generic enough and fit to its primary purposes, which is providing taxonomies which can be either flat (when all nodes are root nodes) or hierarchical.

For instance, imagine a taxonomy like that of IconClass for iconographic "keywords". The taxonomy which will be used will use strings as identifiers for both trees and nodes. These will usually be meaningful IDs, like `christ.hand.right.up` for a node (where each dot here represents a step down the tree), and `iconography` for a tree; but this is up to the taxonomy we want to represent. The store is generic enough to represent any taxonomies, like e.g. product categories, where each category can have subcategories, and each category and subcategory can have a unique key and label.

> If you need to attach more data to nodes, [features](#node-features) can be used for any name=value attribute; for more structured payloads, you can further extend this project by adding new tables attached to each node.

The intended first application of this project is having any number of massive editable taxonomies with high performance for read operations in those [Cadmus](https://vedph.github.io/cadmus-doc)-based projects which rely on huge taxonomies, and still allow users to edit the taxonomy when required.

### Identifiers

The project is designed to use numeric IDs for internal operations (primary keys, foreign keys) and human-friendly string keys for external references (e.g., API calls). This allows for efficient database operations while maintaining usability in external interfaces.

Trees have a unique string key (ID) that can be used to reference them externally, while nodes have a unique string key within their respective tree and internally just use a numeric ID, which is more compact and efficient.

So, a node key is granted to be unique only within its tree, not globally. If you want to have a globally unique node key (besides its numeric ID, which is internal to the database), you need to prefix it with the tree key followed by some separator, like a slash or a dot.

Because keys are the identifiers used by external data (for instance, the Cadmus `TaxoStoreNodesPart` stores node keys), **the key of an existing node cannot be changed**: saving a node whose numeric ID already exists with a different key is rejected (`ArgumentException` in the store, 400 in the API). To "rename" a key, add a new node and delete the old one, updating any external references.

## Projects

- `TaxoStore.Core`: core interfaces and models.
- `TaxoStore.PgSql`: PostgreSQL implementation of the store.
- `TaxoStore.Api.Controllers`: ASP.NET Core Web API controllers and services for the store.
- `TaxoStore.Api`: ASP.NET Core Web API host for the store. This is essentially for demo and testing purposes, as usually consumer APIs will integrate the controllers from `TaxoStore.Api.Controllers` in their own host. This API also includes authentication and authorization using JWT bearer tokens, because the controllers require authentication.
- `TaxoStore.Cli.Core`: Spectre.Console.Cli commands shared by the command-line tool.
- `taxo-tool`: command-line tool (see [DEVELOPER.md](DEVELOPER.md#with-the-cli)).

## Usage

TaxoStore can be integrated into another ASP.NET Core API (`AddTaxoStoreServices`), run as a standalone API (`TaxoStore.Api`), used as a library (`ITaxoStore`), or managed with the `taxo-tool` CLI, which creates and seeds a database from CSV files. Seeding never overwrites existing data: a ready database is never reseeded, unless you explicitly ask the CLI to replace it.

See [DEVELOPER.md](DEVELOPER.md) for:

- [seeding data](DEVELOPER.md#3-seeding-data), with the CLI or automatically from the API, the CSV formats, and database upgrades;
- [the API endpoints](DEVELOPER.md#4-api-endpoints);
- [adding TaxoStore to your own API](DEVELOPER.md#5-adding-taxostore-to-your-own-api);
- [using TaxoStore as a library](DEVELOPER.md#6-using-taxostore-as-a-library).
