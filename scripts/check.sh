#!/usr/bin/env bash
# Runs every check that must pass before a change is done.

set -euo pipefail

cd "$(dirname "$0")/.."

echo "==> Project organization and script tests"
npm test

echo "==> Shell scripts: shellcheck"
shellcheck scripts/*.sh

if [ -d apps/server ]; then
  (
    cd apps/server
    echo "==> Server: restore"
    dotnet restore
    echo "==> Server: formatting and analyzer rules"
    dotnet format --verify-no-changes --no-restore
    echo "==> Server: build, with warnings as errors"
    dotnet build --no-restore -warnaserror
    echo "==> Server: tests"
    dotnet test --no-build
  )
fi

if [ -d apps/web ]; then
  (
    cd apps/web
    echo "==> Web: install"
    npm ci
    echo "==> Web: formatting"
    npm run format:check
    echo "==> Web: lint"
    npm run lint
    echo "==> Web: types, and the API types match the OpenAPI document"
    npm run typecheck
    npm run api:check
    echo "==> Web: tests"
    npm test
    echo "==> Web: build"
    npm run build
  )
fi

echo "==> All checks passed"
