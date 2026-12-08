# LocalNotion agent entrypoint

Use the [Sphere10 workspace master](<D:/Development/Sphere10/AGENTS.md>) and the centrally
registered physical Framework checkout. Keep only product facts and constraints
here; shared workflows, skills, roles and checkout state belong in the workspace.

Website/CMS design, authoring, deployment and operational knowledge is centralized in
[agents/localnotion](../agents/domains/localnotion.md), through the shared
`localnotion-*` skills. `D:\Databases` holds runtime site/database data only.

Local Notion is a cross-platform .NET command-line application and content library that synchronizes Notion resources, renders them through Sphere10.Framework.Web.VisualRenderer, and hosts Notion-authored CMS websites.

Preserve the GPL license and existing linking exception, the MIT Sphere10.Framework.Web.VisualRenderer dependency in the selected Framework checkout, and the vendored Notion.Client provenance. The renderer uses the same Sphere10FrameworkRoot/source-package switch and exact package version as the other Framework libraries. Website themes (cms and its family, page_minimalist, carousel_particles, the section_padding_* and shape_* modifiers, the navbar presets) live in LocalNotion.Core/CMS/Themes and reach the renderer through CMSThemeProvider, which LocalNotion.Core's ModuleConfiguration puts in front of the renderer's built-in themes in the started Framework; the renderer keeps only generic themes. LocalNotion must have no Enterprise/DRM dependencies, embedded product license or license-enforced quotas. Framework references default to the exact public NuGet.org packages selected by Sphere10FrameworkVersion in Directory.Build.props (3.2.3); -p:UseSphere10FrameworkSource=true builds against clean source at ../Framework, configurable through Sphere10FrameworkRoot. No Enterprise checkout/feed is required. Public Framework.Application 3.1.2 still bundles DRM and is rejected. CI (.github/workflows/ci.yml) builds and tests every master push and pull request; a v* tag runs release.yml, which publishes the GitHub release and the ghcr.io/sphere10/local-notion image. build/release.ps1 creates and pushes that tag. Product source: LocalNotion.CLI/** and LocalNotion.Core/** follow Framework source scope. Product NUnit tests: tests/** follow Framework test scope. Modify Notion.Client/** only for necessary SDK capability, preserving its upstream conventions and licensing. Do not invoke sync, publish, integration tests with live credentials, or deployment scripts as a normal build check.

Build: `dotnet build LocalNotion.sln -c Release -p:BuildNumber=0 -p:BuildRevision=0`
Test: `dotnet test tests/LocalNotion.Core.Tests/LocalNotion.Core.Tests.csproj -c Release -p:BuildNumber=0 -p:BuildRevision=0`
Launch: `dotnet run --project LocalNotion.CLI/LocalNotion.CLI.csproj -c Debug -p:BuildNumber=0 -p:BuildRevision=0 -- --help`

Pass an explicit BuildNumber for local verification: otherwise Directory.Build.targets increments the tracked LOCAL-BUILD-NUMBER file. User-facing CMS documentation lives in docs/cms; the embedded blank CMS schema lives with its Core implementation. Keep their supported behavior and command examples aligned.

Keep each public visual-model type in its own matching source file when editing
the rendering models used by LocalNotion. Do not group unrelated public models
inside another model or renderer implementation file.
