# syntax=docker/dockerfile:1.7
# Control plane image. One image, three commands: the API (default), `bin/migrate` and `bin/workers`,
# so migrations and workers can never be older than the code that needs them.
FROM ruby:4.0-slim AS base
ENV RAILS_ENV=production BUNDLE_PATH=/usr/local/bundle BUNDLE_WITHOUT=development:test BUNDLE_FROZEN=true
WORKDIR /app/control

FROM base AS build
RUN apt-get update -qq && apt-get install -y --no-install-recommends build-essential libpq-dev libyaml-dev
COPY src/backend/gems ../gems
COPY src/backend/control/Gemfile src/backend/control/Gemfile.lock ./
RUN bundle install --jobs 4 && rm -rf "$BUNDLE_PATH"/cache

FROM base AS final
RUN apt-get update -qq && apt-get install -y --no-install-recommends libpq5 libyaml-0-2 \
 && rm -rf /var/lib/apt/lists/* \
 && useradd --system --uid 1654 --no-create-home app
COPY --from=build /usr/local/bundle /usr/local/bundle
COPY src/backend/gems ../gems
COPY src/backend/control ./
# Root-owned and read-only for the app user; only /tmp (a tmpfs) is written at run time.
USER app
ENV PORT=8080
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 \
  CMD ["ruby", "-rnet/http", "-e", "exit Net::HTTP.get_response('127.0.0.1', '/health/live', Integer(ENV['PORT'])).is_a?(Net::HTTPSuccess)"]
CMD ["bundle", "exec", "puma"]
