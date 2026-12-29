# frozen_string_literal: true

module UnioPlatform
  MessagingConfig = Data.define(:host, :port, :user, :password, :vhost, :signing_key) do
    def self.from_env(env = Env.new)
      new(
        host: env.string("RABBITMQ_HOST", "localhost"),
        port: env.integer("RABBITMQ_PORT", 5672),
        user: env.string("RABBITMQ_USER", "guest"),
        password: env.string("RABBITMQ_PASSWORD", "guest"),
        vhost: env.string("RABBITMQ_VHOST", "/"),
        signing_key: env.string("MESSAGE_SIGNING_KEY", "")
      )
    end

    def require_signing_key!
      raise ArgumentError, "MESSAGE_SIGNING_KEY is required." if signing_key.to_s.strip.empty?

      self
    end

    # Never print the password or the key.
    def inspect = "#<MessagingConfig #{user}@#{host}:#{port}#{vhost}>"
  end
end
