# frozen_string_literal: true

module UnioPlatform
  # Typed access to environment configuration. Takes any Hash-like source so tests can supply their own.
  class Env
    def initialize(source = ENV)
      @source = source
    end

    def string(name, default = nil)
      v = @source[name]
      v.nil? || v.empty? ? default : v
    end

    def required(name)
      string(name) || raise(ArgumentError, "#{name} must be configured.")
    end

    def integer(name, default)
      v = string(name)
      v ? Integer(v, 10) : default
    end

    def boolean(name, default = false)
      v = string(name)
      v ? v.strip.casecmp?("true") || v.strip == "1" : default
    end

    # Comma separated.
    def list(name, default = [])
      v = string(name)
      v ? v.split(",").map(&:strip).reject(&:empty?) : default
    end
  end
end
