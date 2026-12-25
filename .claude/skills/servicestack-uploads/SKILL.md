---
name: servicestack-uploads
description: Accept, validate, store and serve uploaded files with ServiceStack managed file uploads. Use when a feature needs file attachments, images, avatars, documents or a file input, or needs to control who can download a file.
---

# ServiceStack File Uploads

`AGENTS.md` has the rules for this project. Follow it where it differs from this skill.

`FilesUploadFeature` saves the files sent to an API and populates its DTO with their URL. The database only stores the URL. Don't write your own upload Service or save files in `wwwroot`.

## 1. Configure where files are saved

If the project already registers `FilesUploadFeature`, add an `UploadLocation` to it, as there can only be one. Otherwise add `MyApp/Configure.Uploads.cs`:

```csharp
using MyApp.ServiceModel;
using ServiceStack;
using ServiceStack.IO;

[assembly: HostingStartup(typeof(MyApp.ConfigureUploads))]

namespace MyApp;

public class ConfigureUploads : IHostingStartup
{
    public void Configure(IWebHostBuilder builder) => builder
        .ConfigureServices((context, services) => {
            var appData = new FileSystemVirtualFiles(
                Path.Combine(context.HostingEnvironment.ContentRootPath, "App_Data"));

            services.AddPlugin(new FilesUploadFeature(
                new UploadLocation("receipts", appData,
                    resolvePath: ctx => ctx.GetLocationPath(
                        $"{ctx.UserAuthId}/{Guid.NewGuid():N}.{ctx.FileExtension.ToLower()}"),
                    allowExtensions: ["pdf", "png", "jpg", "jpeg"],
                    maxFileBytes: 10 * 1024 * 1024,
                    allowOperations: FilesUploadOperation.Create | FilesUploadOperation.Read,
                    validateUpload: (req, file) => {
                        if (req.Dto is not CreateReceipt)
                            throw HttpError.Forbidden("Use CreateReceipt to upload receipts");
                    },
                    validateDownload: (req, file) => {
                        if (file != null && file.Directory.Name != req.GetSession().UserAuthId)
                            throw HttpError.NotFound("File not found");
                    })
            ));
        });
}
```

**The defaults aren't safe.** They let any signed in user upload any type of file, and replace or delete everyone's files. Always set:

- `allowExtensions`: only what's needed. Never allow `html` or `svg` from users, as they can run scripts on your site
- `maxFileBytes`
- `allowOperations`: `Create | Read`, unless users need to replace or delete files by their URL
- `resolvePath`: a generated file name, so users can't overwrite or guess files. Save the original name in its own column if it's displayed
- `validateUpload`: which APIs can upload. Otherwise users can also upload to `/uploads/receipts` directly, without creating a receipt
- `validateDownload`: for private files, that the user can read it. It's a 404 when the file doesn't exist, so `file` can be `null`

By default only signed in users can upload and download. Use `readAccessRole: RoleNames.AllowAnon` for public files, without `validateDownload`, or `writeAccessRole: "Employee"` to only let a role upload.

Save files in `App_Data`, which is kept when the App is deployed. Other folders in the App are replaced.

## 2. Add it to the API

Use the location's name in `[UploadTo]` on a `string` property of the Create and Update APIs:

```csharp
[ValidateIsAuthenticated]
[AutoApply(Behavior.AuditCreate)]
[AutoPopulate(nameof(Receipt.UserId), Eval = "userAuthId")]
public class CreateReceipt : ICreateDb<Receipt>, IReturn<IdResponse>
{
    [ValidateNotEmpty]
    public string Description { get; set; } = "";
    [Input(Type = "file"), UploadTo("receipts")]
    [ValidateRegularExpression("^/uploads/receipts/")]
    public string FileUrl { get; set; } = "";
}
```

- `[ValidateRegularExpression]` requires a file, and rejects requests that send some other URL instead of a file
- Files are saved before the rest of the DTO is validated, so an invalid request can leave an unused file behind
- The data model and migration have a normal `string FileUrl` column. See the `autoquery` skill
- For multiple files use a `List<T>` property, where `T` has any of `FilePath`, `FileName`, `ContentType` and `ContentLength`

## 3. Send it from the UI

Send the form as `multipart/form-data` with an `<input type="file">` whose name matches the property. Generated Auto forms do this from the `[Input]` attribute. In a custom JavaScript form use `apiForm()`:

```js
const api = await client.apiForm(new CreateReceipt(), new FormData(form))
```

Download or display the file from its URL, e.g. `/uploads/receipts/...`.

## 4. Verify

```bash
curl -ks -b $J $B/api/CreateReceipt -F description=Lunch -F 'fileUrl=@receipt.pdf'
```

`$B` and `$J` are the base URL and sign in cookies from the `servicestack-api` skill. Then add tests, sending the file with the `HttpClient` of a signed in user:

```csharp
var client = await app.CreateApiClientAsync("employee@email.com");
using var form = new MultipartFormDataContent();
form.Add(new StringContent("Lunch"), "description");
form.Add(new ByteArrayContent([1, 2, 3]), "fileUrl", "receipt.pdf");
var response = await client.GetHttpClient()!.PostAsync("/api/CreateReceipt", form);
Assert.That(response.IsSuccessStatusCode);
```

Test that:

- A file with another extension is refused
- Another user, and a signed out user, can't download a private file
- Another user can't delete it with `DELETE` on its URL

Docs: [managed file uploads](https://docs.servicestack.net/locode/files-overview)
