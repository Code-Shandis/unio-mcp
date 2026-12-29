#!/bin/sh
# Backend tests and static analysis in disposable containers; Docker is the only prerequisite.
# Usage: scripts/test.sh [all|unit|integration|planes|lint]
set -eu
cd "$(dirname "$0")/.."
compose="docker compose -f infrastructure/docker/docker-compose.test.yml"
trap '$compose down -v --remove-orphans >/dev/null 2>&1' EXIT
$compose build tests
$compose run --rm tests bash scripts/test-in-container.sh "${1:-all}"
