# frozen_string_literal: true

require "test_helper"

class RedisCacheTest < ActiveSupport::TestCase
  test "falls back to the source when the cache is down" do
    cache = Adapters::Cache::RedisCache.new(url: "redis://127.0.0.1:1/0")
    assert_equal({ "a" => 1 }, cache.fetch("k", 5) { { "a" => 1 } })
    cache.delete("k")
  end

  test "caches values but never misses" do
    cache = Adapters::Cache::RedisCache.new(url: ENV.fetch("REDIS_URL"))
    key = "test:#{SecureRandom.hex}"
    assert_nil cache.fetch(key, 5) { nil }
    assert_equal "v", cache.fetch(key, 5) { "v" }
    assert_equal "v", cache.fetch(key, 5) { "other" }
    cache.delete(key)
    assert_equal "other", cache.fetch(key, 5) { "other" }
  end
end
