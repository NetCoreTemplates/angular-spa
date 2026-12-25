---
name: autoquery
description: Add or change database tables and their CRUD or query APIs with ServiceStack AutoQuery and OrmLite. Use when creating a data model, adding, renaming or removing columns, writing migrations, relating or joining tables, limiting users to their own rows, or adding filters, sorting or paging to a Query API. Covers new features that store data.
---

# AutoQuery

`AGENTS.md` has the rules for this project. Follow it where it differs from this skill.

AutoQuery implements query and CRUD APIs from their Request DTOs, so don't write a Service for them. A new feature needs two files: its DTOs and a migration.

## 1. Data model and APIs

Add both to `MyApp.ServiceModel/<Feature>.cs`:

```csharp
using System.Collections.Generic;
using ServiceStack;
using ServiceStack.DataAnnotations;

namespace MyApp.ServiceModel;

public class Product : AuditBase
{
    [AutoIncrement]
    public int Id { get; set; }
    [Index(Unique = true)]
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public string? Notes { get; set; }
}

[Tag("Products")]
[ValidateIsAuthenticated]
[AutoApply(Behavior.AuditQuery)]
public class QueryProducts : QueryDb<Product>
{
    public int? Id { get; set; }
    public List<int>? Ids { get; set; }
    public string? NameContains { get; set; }
    public decimal? MinPrice { get; set; }
}

[Tag("Products")]
[ValidateHasRole("Employee")]
[AutoApply(Behavior.AuditCreate)]
public class CreateProduct : ICreateDb<Product>, IReturn<IdResponse>
{
    [ValidateNotEmpty]
    public string Sku { get; set; } = "";
    [ValidateNotEmpty]
    public string Name { get; set; } = "";
    [ValidateGreaterThan(0)]
    public decimal Price { get; set; }
    [Input(Type = "textarea")]
    public string? Notes { get; set; }
}

[Tag("Products")]
[ValidateHasRole("Employee")]
[AutoApply(Behavior.AuditModify)]
public class UpdateProduct : IPatchDb<Product>, IReturn<IdResponse>
{
    public int Id { get; set; }
    [ValidateNotEmpty]
    public string? Sku { get; set; }
    [ValidateNotEmpty]
    public string? Name { get; set; }
    [ValidateGreaterThan(0)]
    public decimal? Price { get; set; }
    [Input(Type = "textarea")]
    public string? Notes { get; set; }
}

[Tag("Products")]
[ValidateHasRole("Manager")]
[AutoApply(Behavior.AuditSoftDelete)]
public class DeleteProduct : IDeleteDb<Product>, IReturnVoid
{
    public int Id { get; set; }
}
```

- `AuditBase` adds the created, modified and deleted columns, which `[AutoApply]` populates. Without it, remove the `[AutoApply]` attributes
- `AuditSoftDelete` marks the row as deleted and `AuditQuery` hides deleted rows. Use them together
- `IPatchDb<T>` only updates the properties sent, so make all of them except the primary key nullable. Repeat the validation from the Create API, which only applies to properties that are sent
- Sending `null` doesn't clear a field. Name the fields to clear in the query string instead: `PATCH /api/UpdateProduct?reset=Notes`, or `client.api(request, { reset: 'Notes' })` in JavaScript. Only use it for optional fields, as one with validation returns an error or keeps its value
- `[ValidateHasRole]` and other auth attributes protect an API. Without one it's public. Choose who can use each API, including queries
- A public query also returns audit columns like `CreatedBy`, which has the user's email. See [Public queries](#public-queries)
- `[Input]` customizes the field in generated forms

If it exists, `MyApp.ServiceModel/Bookings.cs` is a complete example.

### Rows owned by a user

`[ValidateIsAuthenticated]` lets **any** signed in user read and change **every** row. When rows belong to a user, save their id and filter every API by it:

```csharp
public class Note : AuditBase
{
    [AutoIncrement]
    public int Id { get; set; }
    [Index]
    public string UserId { get; set; } = "";
    public string Title { get; set; } = "";
}

[ValidateIsAuthenticated]
[AutoApply(Behavior.AuditQuery)]
[AutoFilter(QueryTerm.Ensure, nameof(Note.UserId), Eval = "userAuthId")]
public class QueryNotes : QueryDb<Note>
{
    public int? Id { get; set; }
}

[ValidateIsAuthenticated]
[AutoApply(Behavior.AuditCreate)]
[AutoPopulate(nameof(Note.UserId), Eval = "userAuthId")]
public class CreateNote : ICreateDb<Note>, IReturn<IdResponse>
{
    [ValidateNotEmpty]
    public string Title { get; set; } = "";
}

[ValidateIsAuthenticated]
[AutoApply(Behavior.AuditModify)]
[AutoFilter(QueryTerm.Ensure, nameof(Note.UserId), Eval = "userAuthId")]
public class UpdateNote : IPatchDb<Note>, IReturn<IdResponse>
{
    public int Id { get; set; }
    [ValidateNotEmpty]
    public string? Title { get; set; }
}

[ValidateIsAuthenticated]
[AutoApply(Behavior.AuditSoftDelete)]
[AutoFilter(QueryTerm.Ensure, nameof(Note.UserId), Eval = "userAuthId")]
public class DeleteNote : IDeleteDb<Note>, IReturnVoid
{
    public int Id { get; set; }
}
```

- Don't add `UserId` to the Create or Update DTOs, or users could change the owner
- Updating another user's row fails with a 409 as no rows match
- Add a test that a second user can't read, update or delete the row

### Related tables

```csharp
public class Category
{
    [AutoIncrement]
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class Item
{
    [AutoIncrement]
    public int Id { get; set; }
    public string Name { get; set; } = "";
    [ForeignKey(typeof(Category), OnDelete = "RESTRICT")]
    public int CategoryId { get; set; }
    [Reference]
    public Category? Category { get; set; }               // Loaded using CategoryId
    [Reference]
    public List<ItemComment> Comments { get; set; } = []; // Loaded using ItemComment.ItemId
}

public class ItemComment
{
    [AutoIncrement]
    public int Id { get; set; }
    [ForeignKey(typeof(Item), OnDelete = "CASCADE")]
    public int ItemId { get; set; }
    public string Text { get; set; } = "";
}

[ValidateIsAuthenticated]
public class QueryItems : QueryDb<Item>
{
    public int? Id { get; set; }
}
```

- Query APIs load `[Reference]` properties, which aren't columns. Leave them out of the migration's copy of the model
- `[Reference]` loads **all** related rows, including soft deleted ones and those another user owns. If some need to be hidden, leave out the `[Reference]` and query them with their own API
- An id that doesn't exist fails with a database error. To return a field error instead, add a custom validator to the Create and Update APIs, as described in the `servicestack-api` skill
- In the migration, create the table that's referenced first and drop it last

To filter or sort by a related table's columns, or to return them in the same row, join it and return a custom type. Prefix the other table's columns with its name:

```csharp
public class ItemInfo
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string CategoryName { get; set; } = "";
}

[ValidateIsAuthenticated]
public class QueryItemInfos : QueryDb<Item, ItemInfo>, IJoin<Item, Category>
{
    public string? CategoryName { get; set; }
}
```

Use `ILeftJoin<Item, Category>` to include rows without a related row.

### Public queries

Return a type with only the columns to publish, e.g. `QueryDb<Product, ProductInfo>`. Callers can still **filter** by the other columns in the query string, which lets them guess their values. If a table has private data, use a Service for its public API instead.

## 2. Migration

Add the next numbered class to `MyApp/Migrations/`, e.g. `Migration1001.cs`. Declare a copy of the model inside it instead of using the one in `MyApp.ServiceModel`, so the migration doesn't change when the model does:

```csharp
using ServiceStack;
using ServiceStack.DataAnnotations;
using ServiceStack.OrmLite;

namespace MyApp.Migrations;

public class Migration1001 : MigrationBase
{
    public class Product : AuditBase
    {
        [AutoIncrement]
        public int Id { get; set; }
        [Index(Unique = true)]
        public string Sku { get; set; } = "";
        public string Name { get; set; } = "";
        public decimal Price { get; set; }
        public string? Notes { get; set; }
    }

    public override void Up() => Db.CreateTable<Product>();
    public override void Down() => Db.DropTable<Product>();
}
```

To change an existing table, make the change to the model and its APIs in `MyApp.ServiceModel`, then add a new migration with only the columns that change:

```csharp
public class Migration1002 : MigrationBase
{
    public class Product
    {
        public int? Stock { get; set; }           // Add a column
        [RenameColumn("Notes")]
        public string? Description { get; set; }  // Rename a column
    }

    public override void Up() => Db.Migrate<Product>();
    public override void Down() => Db.Revert<Product>();
}
```

Use `[AlterColumn]` to change a column's definition and `[RemoveColumn]` to drop it. New columns on a table with data need to be nullable or have a `[Default]`.

Then run it from the `MyApp` host project, as an App with an existing database doesn't run new migrations by itself:

```bash
dotnet run --AppTasks=migrate
```

Never edit a migration that others may have run. For one that only you've run, run `dotnet run --AppTasks=migrate.revert:last` before changing it, which deletes the data in its tables, then migrate again.

## 3. Verify

Restart the App, update any generated TypeScript DTOs, then call the APIs and add a test as described in the `servicestack-api` skill. Test each filter, and that users without access are refused.

## Filters

Each property on a Query DTO filters by the field in its name:

| Property | Filter |
|---|---|
| `Id`, `Name` | `=` |
| `Ids`, `IdIn` | `IN (...)` |
| `MinPrice`, `PriceFrom`, `SincePrice`, `StartPrice`, `PriceGreaterThanOrEqualTo` | `>=` |
| `PriceAbove`, `PriceOver`, `PriceAfter`, `PriceGreaterThan` | `>` |
| `MaxPrice`, `ToPrice`, `UntilPrice`, `EndPrice`, `PriceLessThanOrEqualTo` | `<=` |
| `PriceBelow`, `PriceUnder`, `PriceBefore`, `PriceLessThan` | `<` |
| `PriceBetween` (2 values) | `BETWEEN` |
| `PriceNotEqualTo` | `<>` |
| `NameContains`, `NameStartsWith`, `NameEndsWith` | Case-insensitive `LIKE` |
| `NotesIsNull`, `NotesIsNotNull` | `IS NULL`, `IS NOT NULL` |

- Multiple filters are combined with `AND`
- These also work in the query string without a property, but only properties are included in generated DTOs
- **A name that doesn't match a field is ignored and returns unfiltered results.** Always test a new filter with a value that excludes rows
- For anything else use `[QueryDbField(Template = "...", Field = "...")]`, or a custom implementation

Every Query API also supports:

| Parameter | Example |
|---|---|
| Sort | `orderBy=-Price,Name` (`-` for descending) |
| Page | `skip=20&take=10` |
| Total | `include=total`, otherwise `total` is 0 |
| Fields | `fields=Id,Name`. Others are returned with their default value |

## Custom implementations

Only when the DTOs can't express it, add a method for the same Request DTO to a Service, which replaces the generated one:

```csharp
public class ProductServices(IAutoQueryDb autoQuery) : Service
{
    public async Task<object> Any(QueryProducts request)
    {
        using var db = autoQuery.GetDb(request, Request);
        var q = autoQuery.CreateQuery(request, Request, db);
        q.And(x => x.Price > 0);
        return await autoQuery.ExecuteAsync(request, q, Request, db);
    }
}
```

`CreateQuery` still applies `[AutoApply]` and `[AutoFilter]`. Queries you write with `Db` don't, so they need their own conditions for soft deleted rows and the row's owner.

Docs: [querying](https://docs.servicestack.net/autoquery/rdbms), [CRUD](https://docs.servicestack.net/autoquery/crud), [migrations](https://docs.servicestack.net/ormlite/db-migrations)
