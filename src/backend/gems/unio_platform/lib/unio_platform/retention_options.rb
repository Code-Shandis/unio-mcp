# frozen_string_literal: true

module UnioPlatform
  # How long finished messaging bookkeeping is kept. The inbox window must stay longer than any broker redelivery
  # horizon, otherwise a redelivered message could be processed twice after its dedupe row was pruned.
  RetentionOptions = Data.define(:interval_minutes, :published_outbox_days, :inbox_days, :worker_hours) do
    def self.from_env(env = Env.new)
      new(
        interval_minutes: env.integer("RETENTION_INTERVAL_MINUTES", 60),
        published_outbox_days: env.integer("RETENTION_PUBLISHED_OUTBOX_DAYS", 7),
        inbox_days: env.integer("RETENTION_INBOX_DAYS", 14),
        worker_hours: env.integer("RETENTION_WORKER_HOURS", 24))
    end

    def interval_seconds = [ interval_minutes, 1 ].max * 60
    def outbox_cutoff(now) = now - ([ published_outbox_days, 1 ].max * 86_400)
    def inbox_cutoff(now) = now - ([ inbox_days, 1 ].max * 86_400)
    def worker_cutoff(now) = now - ([ worker_hours, 1 ].max * 3600)
  end
end
