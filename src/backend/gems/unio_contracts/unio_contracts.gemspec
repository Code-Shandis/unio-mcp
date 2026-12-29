# frozen_string_literal: true

Gem::Specification.new do |s|
  s.name = "unio_contracts"
  s.version = "0.1.0"
  s.summary = "Versioned wire contracts: the only domain knowledge the UNIO Control and Runtime planes share."
  s.authors = [ "The UNIO MCP contributors" ]
  s.license = "Apache-2.0"
  s.files = Dir["lib/**/*.rb"]
  s.required_ruby_version = ">= 3.4"
  # Deliberately no runtime dependencies (enforced by the architecture tests).
end
