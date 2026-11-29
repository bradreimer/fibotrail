# Quality gates

Tracking issue: [#3](https://github.com/bradreimer/fibotrail/issues/3).

## Purpose

This spec defines the checks that every check-in must pass, and how they're run. The checks are
how the maintainer's quality expectations are applied without a manual review of every line.

## User story

As the maintainer, I want one command and one CI job to tell me whether a change meets my quality
expectations, so that nothing unformatted, unlinted, or untested reaches `main`.

## Goals

- One command, `./scripts/check.sh`, runs every check.
- CI runs the same command on every pull request, and a failure blocks the merge.
- CI builds the Docker image on every pull request, so a broken `docker/Dockerfile` fails before
  it merges.
- New functionality can't be added without a unit test that exercises it.
- Formatting is decided by tools, not by opinion.

## Non-goals

- A code coverage percentage target. Coverage is reported, not gated.
- End-to-end tests against a real Immich. Those belong to a later spec.
- Checking the quality of prose. Review does that.

## Requirements

### One command

- `./scripts/check.sh` exits with a failure if any check fails.
- A check verifies and reports. It doesn't rewrite files, so the script gives the same result
  locally and in CI.
- The CI workflow runs `./scripts/check.sh`. Its only other gate is the image build below.

### The image build

Work item: [#211](https://github.com/bradreimer/fibotrail/issues/211).

`docker/Dockerfile` isn't built by `./scripts/check.sh`, because a local Docker isn't required.
Before this gate, only the publish workflow built it, after the merge, so a broken Dockerfile
reached `main` ([#204](https://github.com/bradreimer/fibotrail/issues/204)).

- A second job in `.github/workflows/ci.yml`, **Docker image build**, builds `docker/Dockerfile`
  with `docker/build-push-action` on every pull request and every push to `main`.
- It builds `linux/amd64` only, which needs no emulation. The publish workflow still builds
  `linux/amd64` and `linux/arm64` after the merge, so an arm64-only failure is still found late.
- It pushes nothing and signs in to no registry.
- It reads and writes the GitHub Actions cache (`type=gha`), so a build with unchanged layers is
  fast. The time saved isn't measured yet.
- An organization test, `checkCiWorkflow`, fails if `ci.yml` stops running `./scripts/check.sh`
  or stops building the image this way.

### Checks that run today

- The organization tests and the tests of the shell scripts: `npm test`.
- `shellcheck` on every script in `scripts/`. GitHub's Ubuntu runner has it. On a computer,
  install it with `brew install shellcheck` or `sudo apt install shellcheck`.
- Text formatting, checked by an organization test: every text file ends with one newline, uses
  LF line endings, and has no trailing spaces. `.editorconfig` states the same rules for editors.

### Checks added with the backend

When `apps/server` exists, `./scripts/check.sh` must also run:

- `dotnet format --verify-no-changes` for formatting and analyzer rules.
- `dotnet build` with warnings treated as errors.
- `dotnet test` for the xUnit tests.

Every C# project in `apps/server/src` has a test project of the same name with a `.Tests` suffix
in `apps/server/tests`.

### Checks added with the UI

When `apps/web` exists, `./scripts/check.sh` must also run, through npm scripts in `apps/web`:

- `npm run format:check` for Prettier.
- `npm run lint` for ESLint.
- `npm run typecheck` for the TypeScript compiler.
- `npm run api:check`, which fails when the generated API types differ from the OpenAPI document
  in `apps/web/src/api/openapi.json`.
- `npm test` for Vitest.
- `npm run build`, so a change that breaks the production build fails before it merges.

The script installs the UI packages with `npm ci` first, so the versions are the ones in
`package-lock.json`.

### Tests for new functionality

- A change that adds or changes behavior includes a unit test that fails without the change.
- A bug fix includes a regression test.
- The pull request description says which tests cover the change.

## Acceptance criteria

- `./scripts/check.sh` passes on a clean checkout of `main`.
- A file with trailing spaces or CRLF line endings fails a test that names the file.
- Adding `apps/server` or `apps/web` without the matching steps in `./scripts/check.sh` fails a
  test that names the missing step.
- A C# project without a matching test project fails a test that names the project.
- CI fails a pull request when `./scripts/check.sh` fails.
- CI fails a pull request that breaks `docker/Dockerfile`, and passes on `main`.

## Open questions

None.
