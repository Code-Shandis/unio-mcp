# frozen_string_literal: true

module Domain
  # How Control interprets what the runtime reported back.
  module RuntimeSync
    IN_SYNC = "InSync"
    # Control has a newer configuration version than the runtime has acknowledged (or it never acknowledged).
    PENDING = "Pending"

    UNKNOWN_HEALTH = "unknown" # no probe reported (never probed, disabled, or not probed by this runtime)
    STALE_HEALTH = "stale"     # the runtime stopped reporting

    HEALTH_FRESHNESS = 15 * 60  # re-reported at least every 5 minutes; three missed = stale
    CATALOG_FRESHNESS = 2 * 3600 # refreshed at least hourly; two missed = stale
    WORKER_ONLINE_WINDOW = 30   # workers report every 10s

    module_function

    def state(desired_version, acked_version)
      acked_version && acked_version >= desired_version ? IN_SYNC : PENDING
    end

    def health(status, checked_at, now)
      return UNKNOWN_HEALTH if status.nil?

      now - checked_at > HEALTH_FRESHNESS ? STALE_HEALTH : status
    end

    def catalog_stale?(discovered_at, now) = now - discovered_at > CATALOG_FRESHNESS
  end
end
