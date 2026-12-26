---
name: servicestack-api
description: Create, change, protect, call or test ServiceStack C# APIs. Use for work on Request/Response DTOs in MyApp.ServiceModel, Services in MyApp.ServiceInterface, validation, auth and roles, signing in with curl, API integration tests, or when an API returns an unexpected result.
---

# ServiceStack APIs

`AGENTS.md` has the rules for this project. Follow it where it differs from this skill.

For querying or CRUD on a database table use the `autoquery` skill instead, which doesn't need an implementation.

Each API is a Request DTO. Its name is its route: `GetBooking` is called at `/api/GetBooking`.

## 1. Define the DTOs

Keep all DTOs for a feature in one file in `MyApp.ServiceModel/`:

```csharp
[Tag("Bookings")]
[ValidateHasRole("Employee")]
public class GetBooking : IGet, IReturn<GetBookingResponse>
{
    [ValidateGreaterThan(0)]
    public int Id { get; set; }
}
public class GetBookingResponse
{
    public Booking? Result { get; set; }
    public ResponseStatus? ResponseStatus { get; set; }
}
```

- Specify the response with `IReturn<T>`, or `IReturnVoid` if there is none
- Specify the HTTP method with `IGet`, `IPost`, `IPut`, `IPatch` or `IDelete`. The default is POST
- Return one item in `T? Result`, many of the same type in `List<T> Results`, otherwise use descriptive property names
- Include `ResponseStatus? ResponseStatus` in Response DTOs, which is populated with any errors
- Shared types that aren't a Request or Response DTO go in the `MyApp.ServiceModel.Types` namespace

## 2. Validate and protect

Use attributes instead of checks in the implementation:

| Attribute | On | Requires |
|---|---|---|
| `[ValidateNotEmpty]`, `[ValidateGreaterThan(0)]`, [others](https://docs.servicestack.net/declarative-validation) | Property | A valid value |
| `[ValidateIsAuthenticated]` | Request DTO | Any signed in user |
| `[ValidateHasRole("Employee")]` | Request DTO | A user with the role |
| `[ValidateIsAdmin]` | Request DTO | An Admin user |
| `[ValidateApiKey]` | Request DTO | A valid API Key |

An API without an auth attribute is public. Use the same or stricter auth as other APIs that return the same data.

These don't check who owns a row. If it belongs to a user, compare its owner with `(await GetSessionAsync()).UserAuthId` in the implementation and throw `HttpError.NotFound()` if they differ.

For rules that need the database or other properties, add a validator to `MyApp.ServiceInterface/`. No registration is needed, and it also works for AutoQuery APIs:

```csharp
public class CreateItemValidator : AbstractValidator<CreateItem>
{
    public CreateItemValidator(IDbConnectionFactory dbFactory)
    {
        RuleFor(x => x.CategoryId).MustAsync(async (id, token) => {
            using var db = await dbFactory.OpenDbConnectionAsync(token);
            return await db.ExistsAsync<Category>(x => x.Id == id, token);
        }).WithErrorCode("NotFound").WithMessage("Category does not exist");
    }
}
```

It needs `using ServiceStack.FluentValidation;`.

## 3. Implement

Add a method to a `Service` in `MyApp.ServiceInterface/`. No registration is needed:

```csharp
public class BookingServices(ILogger<BookingServices> log) : Service
{
    public async Task<object> Get(GetBooking request)
    {
        return new GetBookingResponse {
            Result = await Db.SingleAsync<Booking>(x => x.Id == request.Id && x.DeletedDate == null)
                ?? throw HttpError.NotFound("Booking does not exist")
        };
    }
}
```

- Name the method after the HTTP method, or `Any` to handle all of them
- Return `object` or `Task<object>`
- `Db` returns every row. Exclude soft deleted rows with `DeletedDate == null` when the table derives from `AuditBase`
- Use `Db` for OrmLite, `Request` for the current request and `await GetSessionAsync()` for the signed in user. Inject anything else in the primary constructor
- Call other APIs with `Gateway`, as described in [Internal APIs](#internal-apis)
- Send emails and do slow or scheduled work in a background job. See the `servicestack-jobs` skill
- Throw `HttpError.NotFound()`, `HttpError.Forbidden()`, `HttpError.Conflict()` or `ArgumentException` for errors. Don't catch exceptions to populate `ResponseStatus`

### Internal APIs

Calls made with `Gateway` are internal, so they run the API's validation but not its auth attributes. Check access in the API, page or action that receives the request, then pass what the internal API needs as properties. Get the user's id from the authenticated session, never from the request:

```csharp
public class NoteServices : Service
{
    public async Task<object> Post(AddNote request)
    {
        var userId = (await GetSessionAsync()).UserAuthId;
        return await Gateway.SendAsync(new CreateUserNote { UserAuthId = userId, Title = request.Title });
    }
}
```

An API that trusts a property like `UserAuthId` shouldn't also be callable over HTTP. Limit it to internal calls:

```csharp
[Restrict(RequestAttributes.InProcess)]
public class CreateUserNote : IPost, IReturn<IdResponse>
{
    public string UserAuthId { get; set; } = "";
    public string Title { get; set; } = "";
}
```

HTTP requests to it return a 403, and it's left out of generated DTOs. The restriction isn't enforced in `TestApp`, as its requests don't have an IP address, so use `curl` to check it.

## 4. Update generated DTOs

If the UI uses generated TypeScript or JavaScript DTOs, update them as described in `AGENTS.md`. Never edit them by hand.

## 5. Verify

Restart the App, as hot reload doesn't add new APIs, then call it. `AGENTS.md` describes how to run it, and lists the URL and the users created in development. This example uses the Bookings APIs, which not every project has:

```bash
B=https://localhost:5001; J=$(mktemp)
curl -ks -o /dev/null -w '%{http_code}\n' -c $J $B/api/Authenticate -H 'content-type: application/json' \
  -d '{"provider":"credentials","userName":"employee@email.com","password":"p@55wOrd"}'

curl -ks -b $J "$B/api/QueryBookings?Id=1"
curl -ks -b $J $B/api/CreateBooking -H 'content-type: application/json' \
  -d '{"name":"Test","roomType":"Queen","roomNumber":5,"cost":99,"bookingStartDate":"2030-01-01"}'
curl -ks -b $J -X PATCH $B/api/UpdateBooking -H 'content-type: application/json' -d '{"id":1,"cost":101}'
```

| Response | Meaning |
|---|---|
| 401, or 302 to a login page | Not signed in, use the cookies from `Authenticate` |
| 403, or 302 to `AccessDenied` | Signed in without the required role |
| 400 | Invalid, see `responseStatus.errors` for each field |
| 404, or HTML instead of JSON | The API doesn't exist in the running App. Check its name and restart the App |

Unknown query string parameters and JSON properties are ignored, so check spelling when a value has no effect.

Then add a test to `MyApp.Tests`. If it has a `TestApp.cs`, use it to test the real App in-memory with a new database, following `BookingsTests.cs`:

```csharp
var client = await app.CreateApiClientAsync("employee@email.com");
var api = await client.ApiAsync(new GetBooking { Id = 1 });
Assert.That(api.Response?.Result?.Name, Is.EqualTo("First Booking!"));
```

Test that users without access are refused as well as the successful result. The client's `api.Error?.ErrorCode` is `Unauthorized` or `Forbidden`. If it's something else, the App redirects refused API requests to a page. `DisableRedirectsForApis()` on the Identity cookies in `Program.cs` returns 401 and 403 instead.
