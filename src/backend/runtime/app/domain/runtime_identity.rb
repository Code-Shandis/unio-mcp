# frozen_string_literal: true

module Domain
  # Identity of this runtime process. A new instance id per start lets Control tell a restart from a long outage.
  RuntimeIdentity = Data.define(:instance_id, :started_at, :role, :build_version) do
    def self.generate
      new(instance_id: SecureRandom.uuid, started_at: Time.now.utc, role: "config-consumer", build_version: "0.1.0")
    end
  end
end
