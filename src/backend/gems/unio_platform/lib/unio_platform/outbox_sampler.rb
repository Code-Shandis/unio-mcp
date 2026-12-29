# frozen_string_literal: true

module UnioPlatform
  # Exports outbox backlog as gauges. A stuck relay or a down broker shows up here long before a user notices
  # stale data. Scrapes read the cached values, never the database.
  class OutboxSampler < PeriodicService
    def initialize(model:, prefix:, interval: 15, **options)
      super(interval: interval, **options)
      @model = model
      @pending = Metrics.gauge(:"#{prefix}_outbox_pending", "Unpublished outbox messages")
      @age = Metrics.gauge(:"#{prefix}_outbox_oldest_pending_age_seconds", "Age of the oldest unpublished outbox message")
    end

    def name = "OutboxSampler(#{@model.table_name})"

    def run_once(now = Time.now.utc)
      backlog = @model.where(published_at: nil)
      pending = backlog.count
      oldest = pending.zero? ? nil : backlog.minimum(:occurred_at)
      age = oldest ? [ now - oldest, 0 ].max.to_f : 0.0
      @pending.set(pending)
      @age.set(age)
      [ pending, age ]
    end
  end
end
