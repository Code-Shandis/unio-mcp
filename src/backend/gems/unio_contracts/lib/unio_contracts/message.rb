# frozen_string_literal: true

module UnioContracts
  # Declarative, strictly typed payload. +from_h+ reads the camelCase wire form and raises
  # InvalidMessage for anything malformed, so bad data is dead-lettered instead of reaching a database.
  #
  #   class Ping < Message
  #     message_type "ping", version: 1
  #     field :server_id, :uuid
  #     field :error, :string, optional: true
  #   end
  class Message
    UUID = /\A\h{8}-\h{4}-\h{4}-\h{4}-\h{12}\z/
    INT64 = (-(2**63)...(2**63))

    Field = Struct.new(:name, :key, :type, :optional)

    class << self
      attr_reader :type_name, :version

      def message_type(name, version:)
        @type_name = name
        @version = version
      end

      def fields = @fields ||= []

      def field(name, type, optional: false)
        key = name.to_s.gsub(/_([a-z])/) { Regexp.last_match(1).upcase }
        fields << Field.new(name, key, type, optional)
        attr_reader name
      end

      def routing_key = MessageTypes.routing_key(type_name, version)

      def from_h(hash)
        raise InvalidMessage, "Payload is not an object." unless hash.is_a?(Hash)

        new(**fields.to_h { |f| [ f.name, read(f, hash[f.key]) ] })
      end

      private

      def read(field, raw)
        if raw.nil?
          return nil if field.optional

          raise InvalidMessage, "Missing field '#{field.key}'."
        end
        Coercions.public_send(field.type, raw)
      rescue ArgumentError, TypeError
        raise InvalidMessage, "Field '#{field.key}' is not a valid #{field.type}."
      end
    end

    def initialize(**values)
      self.class.fields.each do |f|
        raise ArgumentError, "missing #{f.name}" unless values.key?(f.name) || f.optional

        instance_variable_set(:"@#{f.name}", values[f.name])
      end
      unknown = values.keys - self.class.fields.map(&:name)
      raise ArgumentError, "unknown fields: #{unknown.join(', ')}" if unknown.any?

      freeze
    end

    # The camelCase wire form.
    def to_h
      self.class.fields.to_h { |f| [ f.key, Coercions.dump(public_send(f.name)) ] }
    end

    def to_json(*args) = to_h.to_json(*args)

    module Coercions
      module_function

      def uuid(v) = v.is_a?(String) && v.match?(UUID) ? v.downcase : raise(ArgumentError)
      def integer(v) = v.is_a?(Integer) && INT64.cover?(v) ? v : raise(ArgumentError)
      def boolean(v) = [ true, false ].include?(v) ? v : raise(ArgumentError)
      # PostgreSQL text cannot hold NUL, so strip it here rather than fail (and retry) at write time.
      def string(v) = v.is_a?(String) ? v.delete("\u0000") : raise(ArgumentError)
      def time(v) = v.is_a?(String) ? Time.iso8601(v).utc : raise(ArgumentError)
      def string_list(v) = v.is_a?(Array) ? v.map { |i| string(i) } : raise(ArgumentError)

      def catalog_items(v)
        raise ArgumentError unless v.is_a?(Array)

        v.map do |item|
          raise ArgumentError unless item.is_a?(Hash)

          CatalogItem.new(name: string(item["name"]), description: item["description"] && string(item["description"]))
        end
      end

      def dump(v)
        case v
        when Time then v.utc.iso8601(6)
        when Array then v.map { |i| dump(i) }
        when Message then v.to_h
        else v
        end
      end
    end
  end

  # One discovered tool, resource or prompt. Name is the tool/prompt name or the resource URI.
  class CatalogItem < Message
    field :name, :string
    field :description, :string, optional: true

    def ==(other) = other.is_a?(CatalogItem) && name == other.name && description == other.description
  end
end
