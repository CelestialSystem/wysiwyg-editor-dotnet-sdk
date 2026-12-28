# Froala Editor .NET SDK: ASP.NET Core demo

The ASP.NET Core example for the SDK, on .NET 10. It shows saving uploads to disk, resizing images on the server, custom validation, and uploading to Amazon S3.

## Run it

```
dotnet run
```

It opens on `http://localhost:5002/`.

## Where the editor comes from

A deployment unpacks the editor's npm package into `wwwroot/lib/froala-wysiwyg-editor`, and the demo uses that build. Otherwise it loads the editor from jsDelivr, at the version in `bower.json`, which the release workflow keeps in step with the editor. `bower.json` is only read for that version: nothing installs from it.

## Amazon S3

The S3 sample reads `AWS_BUCKET`, `AWS_REGION`, `AWS_KEY_START`, `AWS_ACL`, `AWS_ACCESS_KEY` and `AWS_SECRET_KEY` from the environment.
