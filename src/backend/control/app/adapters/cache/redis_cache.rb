# frozen_string_literal: true

module Adapters
  module Cache
    # Cache-aside that FAILS OPEN: a Redis outage degrades to a direct load and never fails the request.
    # The cache is never a source of truth, and misses (nil) are never cached.
    class RedisCache
      def initialize(url:)
        @redis = Redis.new(url: url, connect_timeout: 1.0, read_timeout: 0.5, write_timeout: 0.5, reconnect_attempts: 0)
      end

      def fetch(key, ttl)
        cached = attempt("read", key) { @redis.get(key) }
        return JSON.parse(cached) if cached

        value = yield
        attempt("write", key) { @redis.set(key, JSON.generate(value), ex: ttl) } unless value.nil?
        value
      end

      def delete(key)
        attempt("invalidation", key) { @redis.del(key) }
      end

      def ping = @redis.ping == "PONG"

      private

      def attempt(operation, key)
        yield
      rescue Redis::BaseError => e
        Rails.logger.warn("Cache #{operation} failed for #{key}; continuing without it: #{e.class}: #{e.message}")
        nil
      end
    end
  end
end
