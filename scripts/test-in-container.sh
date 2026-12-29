#!/bin/sh
# Runs inside the test container (see infrastructure/docker/docker-compose.test.yml).
# Usage: test-in-container.sh [all|unit|integration|planes|lint]
set -eu
suite="${1:-all}"
backend=/repo/src/backend

migrate() {
  (cd "$backend/control" && DB_USER=unio_admin DB_PASSWORD="$DB_ADMIN_PASSWORD" bundle exec ruby bin/migrate)
  (cd "$backend/runtime" && DB_USER=unio_admin DB_PASSWORD="$DB_ADMIN_PASSWORD" bundle exec ruby bin/migrate)
}

unit() {
  for gem in unio_contracts unio_platform; do
    echo "== gem $gem"
    (cd "$backend/gems/$gem" && BUNDLE_GEMFILE="$backend/control/Gemfile" bundle exec ruby -Ilib -Itest -e 'Dir["./test/**/*_test.rb"].each { |f| require f }')
  done
}

integration() {
  migrate
  echo "== control plane"
  (cd "$backend/control" && RAILS_ENV=test DB_PASSWORD="$DB_APP_PASSWORD" bundle exec ruby bin/rails test)
  echo "== runtime plane"
  (cd "$backend/runtime" && RAILS_ENV=test DB_PASSWORD="$DB_RUNTIME_PASSWORD" bundle exec ruby bin/rails test)
}

planes() {
  migrate
  echo "== cross-plane"
  (cd /repo/tests/planes && bundle exec ruby -Itest -e 'Dir["./test/**/*_test.rb"].each { |f| require f }')
}

lint() {
  (cd "$backend/control" && bundle exec rubocop --config /repo/.rubocop.yml ../gems /repo/tests/planes)
  for app in control runtime; do
    echo "== static analysis: $app"
    (cd "$backend/$app" && bundle exec rubocop --config /repo/.rubocop.yml . && bundle exec brakeman --quiet --no-pager --force && bundle exec bundle-audit check --update)
  done
}

case "$suite" in
  all) unit; integration; planes; lint ;;
  unit|integration|planes|lint) "$suite" ;;
  *) echo "unknown suite: $suite" >&2; exit 2 ;;
esac
