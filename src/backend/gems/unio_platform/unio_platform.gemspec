# frozen_string_literal: true

Gem::Specification.new do |s|
  s.name = "unio_platform"
  s.version = "0.1.0"
  s.summary = "Plane-neutral mechanics: signed messaging, outbox relay, consumers, process supervision, metrics, health."
  s.authors = [ "The UNIO MCP contributors" ]
  s.license = "Apache-2.0"
  s.files = Dir["lib/**/*.rb"]
  s.required_ruby_version = ">= 3.4"

  s.add_dependency "activerecord", "~> 8.1"
  s.add_dependency "bunny", "~> 3.0"
  s.add_dependency "concurrent-ruby", "~> 1.3"
  s.add_dependency "prometheus-client", "~> 5.0"
  s.add_dependency "puma", ">= 7"
  s.add_dependency "unio_contracts"
end
