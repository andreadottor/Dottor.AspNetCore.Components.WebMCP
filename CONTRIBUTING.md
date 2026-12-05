# Contributing

Use the SDK in `global.json` and install the .NET 10 runtime to run both target suites. Restore, build Release and run the test suites before proposing changes. Use `tests/verify-package.sh` after packing to check the package and an independent consumer.

Keep the browser adapter aligned with the documented draft. Include browser version and whether the reproduction used a simulated or native API. Keep application authorization and transport concerns outside the library.
