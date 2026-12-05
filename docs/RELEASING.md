# Releasing

Every package has its own version and is released on its own. A release is one tag; the workflow
`.github/workflows/release.yml` does the rest. Nothing is ever published from a local machine, and there is no
NuGet API key anywhere: nuget.org trusted publishing gives the workflow a short-lived key for each release.

## Release tags

A release tag is `<tag name>/<version>`, for example `functional-core/0.1.0-preview.4`.

The tag name is the package id without `Ave.Extensions.`, in lower case, with the words split by hyphens:
`Ave.Extensions.ErrorPaths.AspNetCore` becomes `error-paths-asp-net-core`. A project can override the derived
name with a `ReleaseTagName` property. This command prints every name and fails when two packages share one:

```shell
dotnet msbuild eng/release-tags.proj -nologo
```

The version is a SemVer 2.0 version without build metadata (`1.2.0`, `0.7.0-preview.10`). A version with a
pre-release part (`-preview.4`) becomes a pre-release on GitHub. No version is stored in the project files.
Local builds are `0.0.0-dev`; a release passes the version from the tag with `-p:Version=<version>`.

To see what a tag would release, without releasing anything:

```shell
dotnet msbuild eng/release-tags.proj -nologo -t:ResolveRelease -p:Tag=functional-core/0.1.0-preview.4
```

## Dependencies between our own packages

A library references another package of this repository with a `PackageReference`. Its version in
`Directory.Packages.props` is the lowest version that any package in this repository needs. A project that needs
a newer version sets `VersionOverride` on its reference.

- `UseRepoProjectReferences=true` (the default, for local work and the CI head build): the reference becomes a
  project reference to `libs/*/<PackageId>/<PackageId>.csproj`.
- `UseRepoProjectReferences=false` (release mode): the reference stays a package reference. The packed nuspec
  carries the minimum version, and the lower package is not built.

A test project references only the package it tests. The packages below it come through that package, so in
release mode the tests run against the published minimum versions. Some test projects cannot work that way:
`UnitTests.Extensions.Functional` uses `Ave.Extensions.Functional.FluentAssertions` and
`UnitTests.Extensions.FileSystem` uses `Ave.Extensions.FileSystem.InMemory`, and both helpers depend on the
package under test. In release mode the helper would bring the published version of the package under test next to
the one being built (error CS1704). These projects set `<TestInHeadMode>true</TestInHeadMode>`, and a release runs
them in head mode. In the documents family the same holds for `UnitTests.Extensions.Documents.Fonts`, `.Images`,
`.PageModel` and `.Render.Raster` (their test helper `Ave.Extensions.Documents.TestSupport` depends on Fonts, Images
and PageModel),
`UnitTests.Extensions.Documents.Fluent` (it renders through `Ave.Extensions.Documents`, which depends on Fluent),
`UnitTests.Extensions.Documents.Html` (it renders through `Ave.Extensions.Documents`, which depends on Html),
`UnitTests.Extensions.Documents.Rdl` (it renders through `Ave.Extensions.Documents`, which depends on Rdl) and
`UnitTests.Extensions.Documents.Architecture` (the family's rules, checked on the head build of every library
together).

Other packages of this repository that a test project uses besides the one it tests are package references, like a
library's (for example `Ave.Extensions.Documents.Typesetting` in `UnitTests.Extensions.Documents.Render.Pdf`), so in
release mode they are the published minimum versions too. A test project that tests no package of its own name sets
`<TestedPackageId>`: `UnitTests.Extensions.Documents.Samples` and `.Architecture` test `Ave.Extensions.Documents`.

## What the release workflow does

The workflow starts when a tag `*/*` is pushed. It has three jobs.

1. **Build, test and pack** (`build`):
   - checks that the tagged commit is on `main`;
   - resolves the tag to its package (`eng/release-tags.proj`, target `ResolveRelease`): project, version,
     target frameworks, the minimum versions of our own packages it depends on, and its test projects;
   - builds the package in release mode, runs its test projects in release mode (head mode for the projects above
     that set `TestInHeadMode`), leaving out the tests with the trait `Category=Network`;
   - for `Ave.Extensions.FileSystem.AzureFileStorage` only: runs its integration tests against a real Azure
     storage account on the release-mode build (see "The Azure integration tests in a release" below);
   - packs it from a clean tree in release mode with the version from the tag;
   - verifies the package (`eng/PackageCheck`): file name, id, version, one dependency group per target
     framework, the dependencies on our own packages at exactly their minimum versions, no development version,
     the assemblies and XML documentation per target framework, README and LICENSE, the repository URL and
     commit, and the symbols package.
2. **Publish to nuget.org** (`publish`): runs in the GitHub environment `nuget`, so it waits for approval. It logs
   in with `NuGet/login` (trusted publishing: the GitHub OIDC token is exchanged for an API key that is valid for a
   short time) and pushes the package; the symbols package goes with it.
3. **GitHub release** (`github-release`): runs only after the publish succeeded, and creates the GitHub release for
   the tag with the `.nupkg` and `.snupkg` attached.

The GitHub release comes last on purpose. Until the approval is given and the package is on nuget.org, only the tag
exists: there is no GitHub release for a version that is not on nuget.org.

### The Azure integration tests in a release

A release of `Ave.Extensions.FileSystem.AzureFileStorage` (tag `file-system-azure-file-storage/<version>`) also runs
`IntegrationTests.AzureFileStorage` against a real Azure storage account, as the CI job "Azure integration tests"
does on `main`. The difference is what is tested: CI tests the head build in three modes, the release tests the
release-mode build, which is what goes into the package.

- The build job fails when a repository secret (`AZURE_STORAGE_ACCOUNT_NAME`, `AZURE_STORAGE_ACCOUNT_KEY`) is
  missing, when a test fails or when a test is skipped. Then nothing is published.
- Only the steps that run these tests get the secrets, and only for this package. The publish job never gets them.
- The tests empty the file share they use. A release uses the share `integration-tests-release`, CI uses
  `integration-tests`, so a release and a CI run on `main` can run at the same time. The tests create the share
  when it does not exist.
- A release of any other package does not run these tests and gets no secret.

What to do when a job fails:

- `build` fails: nothing was released. Fix the problem (see below for the tag).
- The approval is refused, or `publish` fails (for example at the nuget.org login): nothing was released. Fix the
  cause, then run the failed jobs again ("Re-run failed jobs"); the package from the `build` job is reused. The push
  uses `--skip-duplicate`, so a version that already reached nuget.org does not fail the rerun.
- Only `github-release` fails: the package is on nuget.org. Run that job again; do not delete or move the tag, the
  version cannot be used again.

## Release one package

1. Make sure the change is on `main` and CI is green. The CI job "Release mode (main only)" builds and tests every
   package the way a release does; the package you release must be green there.
2. Choose the version. A version that reached nuget.org can never be used again.
3. Tag the commit on `main` and push the tag:

   ```shell
   git tag functional-core/0.1.0-preview.4
   git push origin functional-core/0.1.0-preview.4
   ```

4. Watch the workflow run in GitHub Actions. When the build job is done, approve the publish job (environment
   `nuget`). The GitHub release follows the publish.
5. Check the package on nuget.org and the GitHub release. Indexing on nuget.org can take a few minutes.

If the build job fails, fix the problem on `main`, delete the tag (`git push origin :refs/tags/<tag>` and
`git tag -d <tag>`) and tag the fixed commit again. Do that only for a version that was not published. Only a
repository admin can delete a release tag (see "Rulesets for `main` and the release tags").

## A change across two packages

A change that spans two packages is one pull request. Then:

1. Release the lower package.
2. In a new pull request, raise the minimum the upper package needs: the version in `Directory.Packages.props` when
   every package that uses it may require the new version, otherwise a `VersionOverride` on the reference in the
   upper project.
3. Release the upper package.

Raise the minimum only after the lower package is on nuget.org: until then a release-mode build cannot restore it,
and the CI job "Release mode (main only)" shows that as an error. nuget.org lists a new version some time after the
publish job is done; in the first releases from this repository that took between 6 and 26 minutes.

So the CI job "Release mode (main only)" is red on `main` from the merge of a change that adds packages or gives a
package new API another package uses, until the release wave of that change is done. This is expected. In release
mode every package and test project gets the packages it uses from nuget.org, at the minimum version in
`Directory.Packages.props`; until the lower package is released, that version does not have the new API (or a new
package is not on nuget.org at all), so the upper package does not compile there. Each step of the wave turns some of
it green. The job is one job for every family of the repository: while it is red for this reason, read its log to see
that only the expected packages fail, because a new break elsewhere has the same colour.

## The first file-system releases from this repository

The file-system packages on nuget.org stopped at `0.6.0-preview.1`, which targets `netstandard2.1` and `net10.0`
and has no `netstandard2.0` build. On 17 November 2026 all six file-system packages were released from this
repository as `0.7.0-preview.10`, in dependency order, raising the minimum in `Directory.Packages.props` after
each step:

1. `file-system-abstractions`;
2. `file-system`;
3. `file-system-local`, `file-system-in-memory` and `file-system-mime-detective`;
4. `file-system-azure-file-storage`.

Since then the file-system minimums in `Directory.Packages.props` are versions that are on nuget.org, and the CI
job "Release mode (main only)" is green for the file-system packages. A file-system package can be released on
its own; only a change across two packages needs the order described above.

## First release of the documents family

The documents family (`libs/documents`) is new on nuget.org. Its first release is `0.1.0-preview.2` of all 11
packages. The minimum versions of its own packages in `Directory.Packages.props` are already `0.1.0-preview.2`, so
nothing has to be raised between the steps; but in release mode a package restores the packages below it from
nuget.org, so each step starts only when the packages of the step before are on nuget.org (indexing can take a few
minutes). Until the wave is done, the CI job "Release mode (main only)" is red for the documents packages that are
not published yet.

The tag names are the package ids without `Ave.Extensions.`, as for every package:

| Tag name | Package |
|---|---|
| `documents-core` | `Ave.Extensions.Documents.Core` |
| `documents-fonts` | `Ave.Extensions.Documents.Fonts` |
| `documents-images` | `Ave.Extensions.Documents.Images` |
| `documents-page-model` | `Ave.Extensions.Documents.PageModel` |
| `documents-pdf` | `Ave.Extensions.Documents.Pdf` |
| `documents-typesetting` | `Ave.Extensions.Documents.Typesetting` |
| `documents-document-model` | `Ave.Extensions.Documents.DocumentModel` |
| `documents-layout` | `Ave.Extensions.Documents.Layout` |
| `documents-render-pdf` | `Ave.Extensions.Documents.Render.Pdf` |
| `documents-fluent` | `Ave.Extensions.Documents.Fluent` |
| `documents` | `Ave.Extensions.Documents` |

For the release of `0.1.0-preview.4`, use the order in "Release 0.1.0-preview.4 of the documents family" below
(`0.1.0-preview.3` went out by "Release 0.1.0-preview.3 of the documents family").

Release order, lowest layer first (the packages of one step can go in any order):

1. `documents-core` (it needs `Ave.Extensions.Functional` 0.1.0-preview.3 and `Ave.Extensions.ErrorPaths`
   0.0.3-preview.1, both on nuget.org);
2. `documents-fonts`, `documents-images`;
3. `documents-page-model`;
4. `documents-pdf`, `documents-typesetting`, `documents-document-model`: their tests use
   `Ave.Extensions.Documents.TestSupport`, which needs Fonts, Images and PageModel;
5. `documents-layout`, `documents-render-pdf` (its tests also use Typesetting), `documents-fluent`;
6. `documents`.

For example, step 1:

```shell
git tag documents-core/0.1.0-preview.2
git push origin documents-core/0.1.0-preview.2
```

## The documents raster back-end (milestone M2, stage 2)

Stage 2 adds two packages and changes five:

| Tag name | Package | What changed |
|---|---|---|
| `documents-graphics` | `Ave.Extensions.Documents.Graphics` | new |
| `documents-render-raster` | `Ave.Extensions.Documents.Render.Raster` | new |
| `documents-fonts` | `Ave.Extensions.Documents.Fonts` | glyph outlines (`TrueTypeFont.Shape`) |
| `documents-images` | `Ave.Extensions.Documents.Images` | PNG encoder, JPEG decoder |
| `documents-page-model` | `Ave.Extensions.Documents.PageModel` | the page-model contract (`PageModelRules`), moved here from Render.Pdf |
| `documents-render-pdf` | `Ave.Extensions.Documents.Render.Pdf` | uses `PageModelRules` from PageModel |
| `documents` | `Ave.Extensions.Documents` | `ToPages`, `ToPng`, `ToPngPages`, `ToImages` |

The new code of each upper package needs the new version of the lower ones, so this is a change across packages
(see above): release a step, raise the minimums the next step needs in `Directory.Packages.props` once the step is
on nuget.org, then release the next step. The two new packages were in `Directory.Packages.props` with a placeholder
minimum (`0.1.0-preview.2`, a version they never had) until their first release, `0.1.0-preview.3`.

For the release of `0.1.0-preview.4`, use the order in "Release 0.1.0-preview.4 of the documents family" below
(`0.1.0-preview.3` went out by "Release 0.1.0-preview.3 of the documents family").

1. `documents-fonts`, `documents-images`, `documents-graphics`;
2. `documents-page-model` (its tests run in head mode);
3. `documents-render-pdf` (needs the new PageModel), `documents-render-raster` (needs the new Fonts, Images, PageModel
   and Graphics);
4. `documents`.

From the merge of this stage until step 4 is done, the documents rows of "Release mode (main only)" that this stage
turns red are these, and only these (measured with the job's steps on the branch): the libraries `Ave.Extensions.Documents.Render.Pdf`
(it needs `PageModelRules` from the new PageModel), `Ave.Extensions.Documents.Render.Raster` (Graphics is not on
nuget.org) and `Ave.Extensions.Documents` (Render.Raster is not), and the test projects
`UnitTests.Extensions.Documents.Render.Pdf` and `UnitTests.Extensions.Documents.Samples`, for the same reasons. The
release-mode tests of Core, DocumentModel, Graphics, Layout, Pdf and Typesetting stay green: the shared test helper
`Ave.Extensions.Documents.TestSupport` uses only API that is already on nuget.org, so the packages this stage does not
change can still be released in between. The packages of stage 3 (next section) and their test projects are red as
well until their own wave is done.

## The HTML and CSS front-end of the documents family (milestone M2, stage 3)

Stage 3 adds three packages to the documents family:

| Tag name | Package | Needs |
|---|---|---|
| `documents-html-parsing` | `Ave.Extensions.Documents.Html.Parsing` | Core |
| `documents-css` | `Ave.Extensions.Documents.Css` | Core |
| `documents-html` | `Ave.Extensions.Documents.Html` | Core, Html.Parsing, Css |

For the release of `0.1.0-preview.4`, use the order in "Release 0.1.0-preview.4 of the documents family" below
(`0.1.0-preview.3` went out by "Release 0.1.0-preview.3 of the documents family").

They need a Core that has `TextPosition`, which M2 adds: `documents-core/0.1.0-preview.2` on nuget.org does not have
it. So their first release is one wave of three steps:

1. a new release of `documents-core`;
2. once it is on nuget.org, a pull request that raises the minimum version of `Ave.Extensions.Documents.Core` in
   `Directory.Packages.props` to it, then `documents-html-parsing` and `documents-css` (in any order);
3. `documents-html`.

The three packages were in `Directory.Packages.props` with a placeholder minimum (`0.1.0-preview.2`, a version they
never had) until their first release, `0.1.0-preview.3`. They also need a Core that has
`ErrorMetadataKeys.Refusals` (the count of refusals a summary diagnostic carries), which M2 adds as well, so the new
release of `documents-core` in step 1 must be made from a commit that has it.

The minimum is not raised before the new Core is on nuget.org: release mode would then restore a Core that does not
exist. Until the wave is done, the CI job "Release mode (main only)" is red for the three new packages on `main`: in
release mode they restore Core `0.1.0-preview.2` from nuget.org and do not compile.

## The RDL front-end of the documents family

The RDL front-end adds one package:

| Tag name | Package | Needs |
|---|---|---|
| `documents-rdl` | `Ave.Extensions.Documents.Rdl` | Core, Fonts, Images, DocumentModel |

Its first release is `0.1.0-preview.4`, together with the other 16 packages of the family: use "Release 0.1.0-preview.4
of the documents family" below. Its box generation needs a DocumentModel with `Placement` (the placed algorithm's
model), which `documents-document-model/0.1.0-preview.3` does not have and `0.1.0-preview.4` has, and a Core with
`TextPosition`, `ErrorMetadataKeys.Refusals` and `DiagnosticLimits.Aggregate`, which `0.1.0-preview.3` already has. An
earlier plan gave it a wave of its own, in three steps with a pull request between them that raised the minimums. The
wave of `0.1.0-preview.4` replaces that plan: every package goes out at the same version from one commit, so the
minimums are raised once, before the wave.

Its test project `UnitTests.Extensions.Documents.Rdl` runs in head mode (`TestInHeadMode`): its rendering tests use
`Ave.Extensions.Documents`, which depends on the package under test.

## Both parts of M2 in one release wave

For the release of `0.1.0-preview.4`, use the order in "Release 0.1.0-preview.4 of the documents family" below
(`0.1.0-preview.3` went out by "Release 0.1.0-preview.3 of the documents family").

The two sections above each give the order for their own packages. When both are released in one wave, this order
is true for both (the packages of one step can go in any order):

1. `documents-core`;
2. once it is on nuget.org, a pull request that raises the minimum version of `Ave.Extensions.Documents.Core` in
   `Directory.Packages.props` to it, then `documents-fonts`, `documents-images`, `documents-graphics`,
   `documents-html-parsing` and `documents-css`;
3. `documents-page-model` (its tests run in head mode), `documents-html`;
4. `documents-render-pdf` (needs the new PageModel), `documents-render-raster` (needs the new Fonts, Images, PageModel
   and Graphics);
5. `documents`.

Between the steps, raise the minimums the next step needs in `Directory.Packages.props` once the step is on
nuget.org, as both sections say.

The release note of this wave is `libs/documents/docs/release-notes/0.1.0-preview.3.md`; its detail page
`libs/documents/docs/release-notes/0.1.0-preview.3-changes.md` has every break of the public surface against
`0.1.0-preview.2` with what a caller writes instead, the changes a caller will see, and what is new.

## Release 0.1.0-preview.4 of the documents family

All 17 packages of the documents family are released as `0.1.0-preview.4`, from one commit on `main`: the merge
commit of the pull request that raised the minimum versions of the documents packages in `Directory.Packages.props`
to `0.1.0-preview.4`. They are the 16 packages of `0.1.0-preview.3` and `Ave.Extensions.Documents.Rdl`, whose first
release this is. The wave is tags only: no pull request is needed between the levels.

Why one pull request is enough. Only release mode (`UseRepoProjectReferences=false`) reads these minimums: there a
package restores every documents package it uses at its minimum version, and its nuspec carries that version
(`eng/PackageCheck` checks that it is exactly the minimum). The pull request checks build and test in head mode,
where the references are project references and the minimums are not read, so they stay green. A release build of a
tag restores only the packages of the levels below it, at `0.1.0-preview.4`. The API that the RDL front-end added to
Core, Typesetting and DocumentModel is in that version, so no minimum has to be raised during the wave, and the
three-step wave of "The RDL front-end of the documents family" is not needed.

On `main`, the CI job "Release mode (main only)" is red for the documents packages from the merge until level 5 is on
nuget.org: every documents library except Core, and the release-mode tests of every documents package except Core,
restore a documents package at `0.1.0-preview.4`. Not level 6: that job builds the libraries and runs the release-mode
tests, and none of them restores `Ave.Extensions.Documents` itself from nuget.org (the samples and their tests
reference it as a project), so it needs the packages up to level 5 only. The job runs only on a push to `main`;
publishing a level does not run it again. To see it green, wait until every package of level 5 is on nuget.org, open
the last CI run of `main` in GitHub Actions and choose "Re-run failed jobs". Until then, read its log: only documents
packages may fail there, because a new break in another family has the same colour.

### The levels

Every tag of a level can be pushed once every package of the level before is on nuget.org. The packages of one
level can go in any order. "Needs" is what the release build restores from nuget.org: the documents packages the
package depends on, and the ones its release-mode tests use. Eight test projects run in head mode and need nothing
from nuget.org: those of Fonts, Images, PageModel, Render.Raster, Fluent, Html and Rdl, and
`UnitTests.Extensions.Documents.Architecture` (see "Dependencies between our own packages"). The levels are those of
`0.1.0-preview.3`, with `documents-rdl` in level 5 and `documents` needing it.

| Level | Tag name | Package | Needs |
|---|---|---|---|
| 1 | `documents-core` | `Ave.Extensions.Documents.Core` | `Ave.Extensions.Functional` and `Ave.Extensions.ErrorPaths`, already on nuget.org |
| 2 | `documents-fonts` | `Ave.Extensions.Documents.Fonts` | Core (its tests run in head mode) |
| 2 | `documents-images` | `Ave.Extensions.Documents.Images` | Core (its tests run in head mode) |
| 2 | `documents-graphics` | `Ave.Extensions.Documents.Graphics` | Core |
| 2 | `documents-html-parsing` | `Ave.Extensions.Documents.Html.Parsing` | Core |
| 2 | `documents-css` | `Ave.Extensions.Documents.Css` | Core |
| 3 | `documents-page-model` | `Ave.Extensions.Documents.PageModel` | Core, Fonts, Images (its tests run in head mode) |
| 4 | `documents-pdf` | `Ave.Extensions.Documents.Pdf` | Core; its tests use `Ave.Extensions.Documents.TestSupport`, which needs Fonts, Images and PageModel |
| 4 | `documents-typesetting` | `Ave.Extensions.Documents.Typesetting` | Core, Fonts; its tests use TestSupport (Images, PageModel) |
| 4 | `documents-document-model` | `Ave.Extensions.Documents.DocumentModel` | Core, Images; its tests use TestSupport (Fonts, PageModel) |
| 4 | `documents-render-raster` | `Ave.Extensions.Documents.Render.Raster` | Core, Fonts, Images, Graphics, PageModel (its tests run in head mode) |
| 5 | `documents-layout` | `Ave.Extensions.Documents.Layout` | Core, Fonts, PageModel, Typesetting, DocumentModel; its tests use TestSupport (Images) |
| 5 | `documents-render-pdf` | `Ave.Extensions.Documents.Render.Pdf` | Core, Fonts, Images, PageModel, Pdf; its tests also use Typesetting |
| 5 | `documents-fluent` | `Ave.Extensions.Documents.Fluent` | Core, Fonts, Images, DocumentModel (its tests run in head mode) |
| 5 | `documents-html` | `Ave.Extensions.Documents.Html` | Core, Fonts, Html.Parsing, Css, DocumentModel (its tests run in head mode) |
| 5 | `documents-rdl` | `Ave.Extensions.Documents.Rdl` | Core, Fonts, Images, DocumentModel (its tests run in head mode) |
| 6 | `documents` | `Ave.Extensions.Documents` | Layout, Render.Pdf, Render.Raster, Fluent, Html, Rdl; its tests use TestSupport (Fonts, Images, PageModel) |

### The commands per level

Run every block in the same shell. First set the commit and the check, once:

```shell
git fetch origin
commit=$(git rev-parse origin/main)
git log -1 --format='%H %s' "$commit"
check() {
  for id in "$@"; do
    lower=$(printf '%s' "$id" | tr '[:upper:]' '[:lower:]')
    if curl -s "https://api.nuget.org/v3-flatcontainer/$lower/index.json" | grep -q '"0.1.0-preview.4"'; then
      echo "$id: there"
    else
      echo "$id: NOT YET"
    fi
  done
}
```

The line that `git log` prints must be the merge commit of the pull request that raised the minimums to
`0.1.0-preview.4` (the same hash as on that pull request). If another pull request was merged after it, set the
commit by hand: `commit=<hash of that merge commit>`. Every tag goes on this one commit. In a new shell, run the block
again, but with `commit=<the hash you checked>` instead of the `git rev-parse` line.

`check` takes package ids and prints one line per id: `there` when nuget.org gives `0.1.0-preview.4` to a restore,
`NOT YET` otherwise. Push a level only when every package of the level before says `there`. Indexing can take a few
minutes after the publish job is done (between 6 and 26 minutes in the first releases from this repository).

Each pushed tag starts its own release run. When its build job is done, approve its publish job (environment
`nuget`). The GitHub release of the tag follows its publish by itself.

Level 1:

```shell
git tag documents-core/0.1.0-preview.4 "$commit"
git push origin documents-core/0.1.0-preview.4
```

Before level 2:

```shell
check Ave.Extensions.Documents.Core
```

Level 2:

```shell
git tag documents-fonts/0.1.0-preview.4 "$commit"
git tag documents-images/0.1.0-preview.4 "$commit"
git tag documents-graphics/0.1.0-preview.4 "$commit"
git tag documents-html-parsing/0.1.0-preview.4 "$commit"
git tag documents-css/0.1.0-preview.4 "$commit"
git push origin documents-fonts/0.1.0-preview.4 documents-images/0.1.0-preview.4 documents-graphics/0.1.0-preview.4 \
  documents-html-parsing/0.1.0-preview.4 documents-css/0.1.0-preview.4
```

Before level 3:

```shell
check Ave.Extensions.Documents.Fonts Ave.Extensions.Documents.Images Ave.Extensions.Documents.Graphics \
  Ave.Extensions.Documents.Html.Parsing Ave.Extensions.Documents.Css
```

Level 3:

```shell
git tag documents-page-model/0.1.0-preview.4 "$commit"
git push origin documents-page-model/0.1.0-preview.4
```

Before level 4:

```shell
check Ave.Extensions.Documents.PageModel
```

Level 4:

```shell
git tag documents-pdf/0.1.0-preview.4 "$commit"
git tag documents-typesetting/0.1.0-preview.4 "$commit"
git tag documents-document-model/0.1.0-preview.4 "$commit"
git tag documents-render-raster/0.1.0-preview.4 "$commit"
git push origin documents-pdf/0.1.0-preview.4 documents-typesetting/0.1.0-preview.4 \
  documents-document-model/0.1.0-preview.4 documents-render-raster/0.1.0-preview.4
```

Before level 5:

```shell
check Ave.Extensions.Documents.Pdf Ave.Extensions.Documents.Typesetting Ave.Extensions.Documents.DocumentModel \
  Ave.Extensions.Documents.Render.Raster
```

Level 5:

```shell
git tag documents-layout/0.1.0-preview.4 "$commit"
git tag documents-render-pdf/0.1.0-preview.4 "$commit"
git tag documents-fluent/0.1.0-preview.4 "$commit"
git tag documents-html/0.1.0-preview.4 "$commit"
git tag documents-rdl/0.1.0-preview.4 "$commit"
git push origin documents-layout/0.1.0-preview.4 documents-render-pdf/0.1.0-preview.4 \
  documents-fluent/0.1.0-preview.4 documents-html/0.1.0-preview.4 documents-rdl/0.1.0-preview.4
```

Before level 6:

```shell
check Ave.Extensions.Documents.Layout Ave.Extensions.Documents.Render.Pdf Ave.Extensions.Documents.Fluent \
  Ave.Extensions.Documents.Html Ave.Extensions.Documents.Rdl
```

Level 6:

```shell
git tag documents/0.1.0-preview.4 "$commit"
git push origin documents/0.1.0-preview.4
```

At the end, `check Ave.Extensions.Documents` says `there` when the wave is done.

### When a build job fails

Nothing of that tag was released. Find the first error in the log of the build job; it is one of three cases.

1. The restore failed with `NU1101` or `NU1102` for an `Ave.Extensions.Documents` package: the tag was pushed before
   the packages of the level below were on nuget.org. Nothing is wrong with the commit or the tag; do not delete the
   tag. Wait until `check` says `there` for every package of the level below, open that release run in GitHub
   Actions and choose "Re-run failed jobs". The run builds the same tag on the same commit again.
2. The package's own build, tests or package check failed, and `check` says `NOT YET` for this package. Fix the
   problem on `main` in a pull request; the fix must not change a package that is already on nuget.org (that is
   case 3). A repository admin deletes the tag (see "Rulesets for `main` and the release tags"):

   ```shell
   git push origin :refs/tags/<tag>
   git tag -d <tag>
   ```

   Then set `commit=<hash of the merge commit of the fix>` and tag this package again, and every later tag too, on
   the new commit. The tags already published stay where they are. The new commit is right for the later tags: a
   release build takes the packages of the levels below from nuget.org at the minimums in
   `Directory.Packages.props`, which the fix does not change, so they are the same on both commits; only the code
   of the tagged package and its head-mode tests come from the commit, and on the old commit they would be the code
   without the fix.
3. A package that is already on nuget.org at `0.1.0-preview.4` turns out wrong. That version can never be used
   again, so leave its tag, fix it on `main` and release it with a new version (`0.1.0-preview.5`).
   The packages that depend on it get the fix only through a raised minimum in `Directory.Packages.props` (a pull
   request once the new version is on nuget.org): stop the wave until then and tag the rest on that merge commit. A
   package that depends on it and is already released needs a new version of its own as well.

When the approval is refused or the publish job fails, see "What the release workflow does".

The release note of this wave is `libs/documents/docs/release-notes/0.1.0-preview.4.md`; its detail page
`libs/documents/docs/release-notes/0.1.0-preview.4-changes.md` has every change of the public surface against
`0.1.0-preview.3` and the changes a caller will see.

## Release 0.1.0-preview.3 of the documents family

This wave is done: the 16 packages went out as `0.1.0-preview.3` on 30 November 2026. For the release of
`0.1.0-preview.4`, use "Release 0.1.0-preview.4 of the documents family" above; this section is the record of the wave
before it.

All 16 packages of the documents family are released as `0.1.0-preview.3`, from one commit on `main`: the merge
commit of the pull request that raised the minimum versions of the documents packages in `Directory.Packages.props`
to `0.1.0-preview.3`. The wave is tags only: no pull request is needed between the levels.

Why one pull request is enough. Only release mode (`UseRepoProjectReferences=false`) reads these minimums: there a
package restores every documents package it uses at its minimum version, and its nuspec carries that version
(`eng/PackageCheck` checks that it is exactly the minimum). The pull request checks build and test in head mode,
where the references are project references and the minimums are not read, so they stay green. A release build of a
tag restores only the packages of the levels below it, at `0.1.0-preview.3`.

On `main`, the CI job "Release mode (main only)" is red for the documents packages from the merge until level 5 is
on nuget.org. Not level 6: that job builds the libraries and runs the release-mode tests, and none of them restores
`Ave.Extensions.Documents` itself from nuget.org (the samples and their tests reference it as a project), so it needs
the packages up to level 5 only. The job runs only on a push to `main`; publishing a level does not run it again. To
see it green, wait until every package of level 5 is on nuget.org, open the last CI run of `main` in GitHub Actions
and choose "Re-run failed jobs".

### The levels

Every tag of a level can be pushed once every package of the level before is on nuget.org. The packages of one
level can go in any order. "Needs" is what the release build restores from nuget.org: the documents packages the
package depends on, and the ones its release-mode tests use.

| Level | Tag name | Package | Needs |
|---|---|---|---|
| 1 | `documents-core` | `Ave.Extensions.Documents.Core` | `Ave.Extensions.Functional` and `Ave.Extensions.ErrorPaths`, already on nuget.org |
| 2 | `documents-fonts` | `Ave.Extensions.Documents.Fonts` | Core (its tests run in head mode) |
| 2 | `documents-images` | `Ave.Extensions.Documents.Images` | Core (its tests run in head mode) |
| 2 | `documents-graphics` | `Ave.Extensions.Documents.Graphics` | Core |
| 2 | `documents-html-parsing` | `Ave.Extensions.Documents.Html.Parsing` | Core |
| 2 | `documents-css` | `Ave.Extensions.Documents.Css` | Core |
| 3 | `documents-page-model` | `Ave.Extensions.Documents.PageModel` | Core, Fonts, Images (its tests run in head mode) |
| 4 | `documents-pdf` | `Ave.Extensions.Documents.Pdf` | Core; its tests use `Ave.Extensions.Documents.TestSupport`, which needs Fonts, Images and PageModel |
| 4 | `documents-typesetting` | `Ave.Extensions.Documents.Typesetting` | Core, Fonts; its tests use TestSupport (Images, PageModel) |
| 4 | `documents-document-model` | `Ave.Extensions.Documents.DocumentModel` | Core, Images; its tests use TestSupport (Fonts, PageModel) |
| 4 | `documents-render-raster` | `Ave.Extensions.Documents.Render.Raster` | Core, Fonts, Images, Graphics, PageModel (its tests run in head mode) |
| 5 | `documents-layout` | `Ave.Extensions.Documents.Layout` | Core, Fonts, PageModel, Typesetting, DocumentModel; its tests use TestSupport (Images) |
| 5 | `documents-render-pdf` | `Ave.Extensions.Documents.Render.Pdf` | Core, Fonts, Images, PageModel, Pdf; its tests also use Typesetting |
| 5 | `documents-fluent` | `Ave.Extensions.Documents.Fluent` | Core, Fonts, Images, DocumentModel (its tests run in head mode) |
| 5 | `documents-html` | `Ave.Extensions.Documents.Html` | Core, Fonts, Html.Parsing, Css, DocumentModel (its tests run in head mode) |
| 6 | `documents` | `Ave.Extensions.Documents` | Layout, Render.Pdf, Render.Raster, Fluent, Html; its tests use TestSupport (Fonts, Images, PageModel) |

### The commands per level

Run every block in the same shell. First set the commit and the check, once:

```shell
git fetch origin
commit=$(git rev-parse origin/main)
git log -1 --format='%H %s' "$commit"
check() {
  for id in "$@"; do
    lower=$(printf '%s' "$id" | tr '[:upper:]' '[:lower:]')
    if curl -s "https://api.nuget.org/v3-flatcontainer/$lower/index.json" | grep -q '"0.1.0-preview.3"'; then
      echo "$id: there"
    else
      echo "$id: NOT YET"
    fi
  done
}
```

The line that `git log` prints must be the merge commit of the pull request that raised the minimums to
`0.1.0-preview.3` (the same hash as on that pull request). If another pull request was merged after it, set the
commit by hand: `commit=<hash of that merge commit>`. Every tag goes on this one commit. In a new shell, run the block
again, but with `commit=<the hash you checked>` instead of the `git rev-parse` line.

`check` takes package ids and prints one line per id: `there` when nuget.org gives `0.1.0-preview.3` to a restore,
`NOT YET` otherwise. Push a level only when every package of the level before says `there`. Indexing can take a few
minutes after the publish job is done (between 6 and 26 minutes in the first releases from this repository).

Each pushed tag starts its own release run. When its build job is done, approve its publish job (environment
`nuget`). The GitHub release of the tag follows its publish by itself.

Level 1:

```shell
git tag documents-core/0.1.0-preview.3 "$commit"
git push origin documents-core/0.1.0-preview.3
```

Before level 2:

```shell
check Ave.Extensions.Documents.Core
```

Level 2:

```shell
git tag documents-fonts/0.1.0-preview.3 "$commit"
git tag documents-images/0.1.0-preview.3 "$commit"
git tag documents-graphics/0.1.0-preview.3 "$commit"
git tag documents-html-parsing/0.1.0-preview.3 "$commit"
git tag documents-css/0.1.0-preview.3 "$commit"
git push origin documents-fonts/0.1.0-preview.3 documents-images/0.1.0-preview.3 documents-graphics/0.1.0-preview.3 \
  documents-html-parsing/0.1.0-preview.3 documents-css/0.1.0-preview.3
```

Before level 3:

```shell
check Ave.Extensions.Documents.Fonts Ave.Extensions.Documents.Images Ave.Extensions.Documents.Graphics \
  Ave.Extensions.Documents.Html.Parsing Ave.Extensions.Documents.Css
```

Level 3:

```shell
git tag documents-page-model/0.1.0-preview.3 "$commit"
git push origin documents-page-model/0.1.0-preview.3
```

Before level 4:

```shell
check Ave.Extensions.Documents.PageModel
```

Level 4:

```shell
git tag documents-pdf/0.1.0-preview.3 "$commit"
git tag documents-typesetting/0.1.0-preview.3 "$commit"
git tag documents-document-model/0.1.0-preview.3 "$commit"
git tag documents-render-raster/0.1.0-preview.3 "$commit"
git push origin documents-pdf/0.1.0-preview.3 documents-typesetting/0.1.0-preview.3 \
  documents-document-model/0.1.0-preview.3 documents-render-raster/0.1.0-preview.3
```

Before level 5:

```shell
check Ave.Extensions.Documents.Pdf Ave.Extensions.Documents.Typesetting Ave.Extensions.Documents.DocumentModel \
  Ave.Extensions.Documents.Render.Raster
```

Level 5:

```shell
git tag documents-layout/0.1.0-preview.3 "$commit"
git tag documents-render-pdf/0.1.0-preview.3 "$commit"
git tag documents-fluent/0.1.0-preview.3 "$commit"
git tag documents-html/0.1.0-preview.3 "$commit"
git push origin documents-layout/0.1.0-preview.3 documents-render-pdf/0.1.0-preview.3 \
  documents-fluent/0.1.0-preview.3 documents-html/0.1.0-preview.3
```

Before level 6:

```shell
check Ave.Extensions.Documents.Layout Ave.Extensions.Documents.Render.Pdf Ave.Extensions.Documents.Fluent \
  Ave.Extensions.Documents.Html
```

Level 6:

```shell
git tag documents/0.1.0-preview.3 "$commit"
git push origin documents/0.1.0-preview.3
```

At the end, `check Ave.Extensions.Documents` says `there` when the wave is done.

### When a build job fails

Nothing of that tag was released. Find the first error in the log of the build job; it is one of three cases.

1. The restore failed with `NU1101` or `NU1102` for an `Ave.Extensions.Documents` package: the tag was pushed before
   the packages of the level below were on nuget.org. Nothing is wrong with the commit or the tag; do not delete the
   tag. Wait until `check` says `there` for every package of the level below, open that release run in GitHub
   Actions and choose "Re-run failed jobs". The run builds the same tag on the same commit again.
2. The package's own build, tests or package check failed, and `check` says `NOT YET` for this package. Fix the
   problem on `main` in a pull request; the fix must not change a package that is already on nuget.org (that is
   case 3). A repository admin deletes the tag (see "Rulesets for `main` and the release tags"):

   ```shell
   git push origin :refs/tags/<tag>
   git tag -d <tag>
   ```

   Then set `commit=<hash of the merge commit of the fix>` and tag this package again, and every later tag too, on
   the new commit. The tags already published stay where they are. The new commit is right for the later tags: a
   release build takes the packages of the levels below from nuget.org at the minimums in
   `Directory.Packages.props`, which the fix does not change, so they are the same on both commits; only the code
   of the tagged package and its head-mode tests come from the commit, and on the old commit they would be the code
   without the fix.
3. A package that is already on nuget.org at `0.1.0-preview.3` turns out wrong. That version can never be used
   again, so leave its tag, fix it on `main` and release it with a new version (`0.1.0-preview.4`).
   The packages that depend on it get the fix only through a raised minimum in `Directory.Packages.props` (a pull
   request once the new version is on nuget.org): stop the wave until then and tag the rest on that merge commit. A
   package that depends on it and is already released needs a new version of its own as well.

When the approval is refused or the publish job fails, see "What the release workflow does".

## One-time setup

### GitHub environment `nuget`

In the repository on GitHub: Settings, Environments, New environment, name `nuget`.

- Required reviewers: the maintainers who approve a publish (at least one).
- Deployment branches and tags: "Selected branches and tags", add a tag rule `*/*`. Then only a release tag can use
  the environment.
- No secrets and no variables: trusted publishing needs neither.

### Rulesets for `main` and the release tags

In the repository on GitHub: Settings, Rules, Rulesets. Two rulesets, both with enforcement status "Active".

A branch ruleset for `main` (target: the default branch). Nobody pushes to `main` directly; every change is a pull
request.

| rule | setting |
|---|---|
| Restrict deletions | on |
| Block force pushes | on |
| Require a pull request before merging | required approvals: 0 |
| Require status checks to pass | one check: `CI result` |

- Required approvals is 0 because there is one maintainer, and GitHub does not accept an approval from the author
  of the pull request.
- `CI result` is the last job of `.github/workflows/ci.yml`. It fails when any other pull request job failed or
  was cancelled. The other jobs cannot be required themselves: most are skipped when their family is not affected.
- The jobs that run on `main` only ("Release mode" and the Azure integration tests) run after the merge. Look at
  the CI run on `main` after merging a pull request.
- Bypass list: the role "Repository admin", with "For pull requests only". An admin can then merge a pull request
  while its check is red, for example when CI itself is broken, but cannot push to `main` directly either.

A tag ruleset for the release tags (target: the pattern `*/*`). A release tag never moves.

| rule | setting |
|---|---|
| Restrict updates | on |
| Restrict deletions | on |

- Bypass list: the role "Repository admin", with "Always": for deleting the tag of a failed build (see "Release
  one package").
- Creating a release tag is not restricted and needs no pull request. The release workflow checks that the tagged
  commit is on `main`, and the publish job waits for approval.

### Trusted publishing policy on nuget.org

Sign in on nuget.org with the account that owns the `Ave.Extensions.*` packages and add a trusted publishing
policy for GitHub Actions (nuget.org documentation:
<https://learn.microsoft.com/nuget/nuget-org/trusted-publishing>):

| field | value |
|---|---|
| Repository owner | `aadversteeg` |
| Repository | `dotnet-extensions` |
| Workflow file | `release.yml` (the file name only, without `.github/workflows/`) |
| Environment | `nuget` |

nuget.org also asks for a policy name and the package owner (the account that owns the packages), and it requires
scopes when a policy is created: the scope says what the keys it hands out may do, and for which packages.

| scope field | value |
|---|---|
| Scope | push new packages and new versions (`package:push`) |
| Packages | glob `Ave.Extensions.*` |

`package:push` and not only "push new versions": the first release of a package that is not on nuget.org yet needs
it. Check the scopes again after editing a policy; editing it in the nuget.org web page can reset them.

`NuGet/login` asks for the API key in the name of a nuget.org user: the `NUGET_USER` value at the top of
`release.yml`, `ahmverst`. It must be the user name of the account that created the policy (not an organization).

While the repository is private, nuget.org cannot read the repository and owner ids from GitHub. The policy is then
temporary for 7 days, and becomes permanent at the first successful login from the workflow. For a public
repository it is permanent at once. Renaming or transferring the repository breaks the policy.

## The documents layout backlog (milestone M2, stage 1)

Nothing is released per stage: stage 1's packages go out with the M2 release of the documents family. Stage 1 changes
six packages and adds none:

| Tag name | Package | What changed |
|---|---|---|
| `documents-core` | `Ave.Extensions.Documents.Core` | the input codes `Invalid.Orphans`, `Invalid.Widows`, `Invalid.LineHeight` |
| `documents-fonts` | `Ave.Extensions.Documents.Fonts` | line metrics as Chromium reads them (`FontMetrics.Line`, USE_TYPO_METRICS) |
| `documents-typesetting` | `Ave.Extensions.Documents.Typesetting` | shaping again at a line break, normalization before shaping |
| `documents-document-model` | `Ave.Extensions.Documents.DocumentModel` | line heights, the strut, orphans and widows; `ModelLimits`, `ModelCheck` |
| `documents-layout` | `Ave.Extensions.Documents.Layout` | page starts and cuts, early breaks, orphans and widows, line heights, the error `EngineDefect` |
| `documents-fluent` | `Ave.Extensions.Documents.Fluent` | `.Orphans()`, `.Widows()`, `.LineHeight…()` |

For the release of `0.1.0-preview.4`, use the order in "Release 0.1.0-preview.4 of the documents family" above
(`0.1.0-preview.3` went out by "Release 0.1.0-preview.3 of the documents family").

Release order within this stage, lowest layer first: `documents-core`; `documents-fonts`; `documents-typesetting`,
`documents-document-model`; `documents-layout`; `documents-fluent`; then `documents` (unchanged code, released with
the new minimums). Each step raises the minimums the next step needs in `Directory.Packages.props` once it is on
nuget.org (a change across packages, see above). From the merge of this stage until the M2 release, the CI job
"Release mode (main only)" is red: Layout and Fluent do not compile against the released `0.1.0-preview.2` packages
(`DocumentModel.LineHeight` is not in them), and the sample goldens that show the strut or the orphans rule differ.

Binary breaks against `0.1.0-preview.2` made by the layout backlog (allowed on the `0.1.0-preview` line). They are
three of the eight breaks of the whole wave; the detail page of the release note
(`libs/documents/docs/release-notes/0.1.0-preview.3-changes.md`) names all eight:

- `Layout.BreakAppeal` has two more values, `LastResort` before `ViolatesAvoid` and `ViolatesOrphansWidows` between
  `ViolatesAvoid` and `Perfect`, so the numbers of the old values moved (`Perfect` was 1, is 3); code compiled against
  the old values must be compiled again.
- `Layout.LayoutResult.Place(BoxFragment, BreakToken?, BreakAppeal)` is replaced by the overload with a fourth, optional
  parameter (the early break); a caller compiled against the old one must be compiled again.
- The default of `LayoutResult.Placed`'s `Appeal` parameter is `Perfect` as before, but the number behind it changed
  with the enumeration (see the first point), so a caller compiled against the old default passes `ViolatesAvoid`.

Pages change without a code change: paragraphs get orphans and widows of 2 (CSS's initial values; `Document.Orphans(1)`
and `.Widows(1)` give the old pages back), every line starts with its paragraph's strut (a line of small text is as
high as the paragraph's own line height), decomposed text is shown with composed glyphs, and bottom padding that does
not fit below a box's content moves to the next page.
