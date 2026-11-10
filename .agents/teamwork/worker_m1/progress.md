# Progress Log

- Last visited: 2026-11-02T00:07:00Z
- Status: In progress.
  1. Survey reports & remediation plan reviewed.
  2. Fixed Server.Tests.csproj ProjectReference evaluation quirk (`SkipGetTargetFrameworkProperties`).
  3. Identified MSTest test suite state leak and test runner behavior.
  4. Now executing code changes:
     - Finding 1: Uniform BadRequest in LoginController.cs + positive unit test in LoginControllerTests.cs.
     - Finding 2: Comprehensive test suite in SelfServiceAppsControllerTests.cs.
     - Finding 3: Authorization checks in ViewerHub.cs + ViewerHubTests.cs.
