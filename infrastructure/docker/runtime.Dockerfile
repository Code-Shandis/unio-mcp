# syntax=docker/dockerfile:1.7
# unio-runtime: Runtime plane image. Built and deployed independently of the Control plane.
FROM ruby:4.0-slim AS base
ENV RAILS_ENV=production BUNDLE_PATH=/usr/local/bundle BUNDLE_WITHOUT=development:test BUNDLE_FROZEN=true
WORKDIR /app/runtime

FROM base AS build
RUN apt-get update -qq && apt-get install -y --no-install-recommends build-essential libpq-dev libyaml-dev
COPY src/backend/gems ../gems
COPY src/backend/runtime/Gemfile src/backend/runtime/Gemfile.lock ./
RUN bundle install --jobs 4 && rm -rf "$BUNDLE_PATH"/cache

FROM base AS final
RUN apt-get update -qq && apt-get install -y --no-install-recommends libpq5 libyaml-0-2 \
 && rm -rf /var/lib/apt/lists/* \
 && useradd --system --uid 1654 --no-create-home app
COPY --from=build /usr/local/bundle /usr/local/bundle
COPY src/backend/gems ../gems
COPY src/backend/runtime ./
# Root-owned and read-only for the app user; only /tmp (a tmpfs) is written at run time.
USER app
ENV PORT=8081
EXPOSE 8081
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 \
  CMD ["ruby", "-rnet/http", "-e", "exit Net::HTTP.get_response('127.0.0.1', '/health/live', Integer(ENV['PORT'])).is_a?(Net::HTTPSuccess)"]
CMD ["bundle", "exec", "ruby", "bin/runtime"]
