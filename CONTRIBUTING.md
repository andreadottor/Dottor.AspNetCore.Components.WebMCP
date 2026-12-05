# Contributing

Use the SDK in `global.json` and install the .NET 10 runtime to run both target suites. Restore, build Release and run the test suites before proposing changes. Use `tests/verify-package.sh` after packing to check the package and an independent consumer.

Keep the browser adapter aligned with the documented draft. Include browser version and whether the reproduction used a simulated or native API. Keep application authorization and transport concerns outside the library.

## Documentation site

From the repository root, restore the pinned DocFX tool and build the site.

```bash
dotnet tool restore
dotnet build src/Dottor.AspNetCore.Components.WebMCP -c Release -f net11.0 -p:CopyLocalLockFileAssemblies=true
dotnet docfx metadata docs/docfx.json --warningsAsErrors
dotnet docfx build docs/docfx.json --warningsAsErrors
```

Open `docs/_site/index.html` through a local static web server. The published content is selected in `docs/docfx.json`. Keep ADRs, implementation notes and verification reports in the repository.

Pull requests build the site. To publish an approved build, set the repository's Pages source to GitHub Actions, dispatch **Documentation** on `main` and select **Deploy the built site to GitHub Pages**. The `github-pages` environment controls deployment approval.
