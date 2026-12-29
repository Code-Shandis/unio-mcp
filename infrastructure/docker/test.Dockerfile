# Toolchain image for tests and static analysis (both planes). Sources are mounted, not copied.
FROM ruby:4.0-slim
RUN apt-get update -qq \
 && apt-get install -y --no-install-recommends build-essential libpq-dev libyaml-dev git \
 && rm -rf /var/lib/apt/lists/*
ENV BUNDLE_JOBS=4
COPY src/backend/gems /repo/src/backend/gems
COPY src/backend/control/Gemfile src/backend/control/Gemfile.lock /repo/src/backend/control/
COPY src/backend/runtime/Gemfile src/backend/runtime/Gemfile.lock /repo/src/backend/runtime/
COPY tests/planes/Gemfile tests/planes/Gemfile.lock /repo/tests/planes/
RUN cd /repo/src/backend/control && bundle install && cd ../runtime && bundle install && cd /repo/tests/planes && bundle install
WORKDIR /repo
