# frozen_string_literal: true

# Strict conversion of untrusted JSON / query input into typed values; anything else is a 400 request.malformed.
module RequestBinding
  extend ActiveSupport::Concern

  INT32 = (-(2**31)...(2**31))

  private

  def json_body
    body = JSON.parse(request.raw_post)
    raise ProblemDetails::Malformed unless body.is_a?(Hash)

    body.transform_keys(&:downcase) # property names are case-insensitive
  rescue JSON::ParserError, EncodingError
    raise ProblemDetails::Malformed
  end

  def string_field(body, name)
    value = body[name.downcase]
    return nil if value.nil?
    raise ProblemDetails::Malformed unless value.is_a?(String) && value.valid_encoding? && !value.include?("\u0000")

    value
  end

  def string_list_field(body, name)
    value = body[name.downcase]
    return nil if value.nil?
    raise ProblemDetails::Malformed unless value.is_a?(Array) && value.all? { |v| v.is_a?(String) && !v.include?("\u0000") }

    value
  end

  def integer_field(body, name, default)
    return default unless body.key?(name.downcase)

    value = body[name.downcase]
    raise ProblemDetails::Malformed unless value.is_a?(Integer) && INT32.cover?(value)

    value
  end

  # A canonical enum name (matched case-insensitively) or its 1-based number, both accepted on the wire.
  # Absent stays nil so validation can report it.
  def enum_value(value, allowed)
    return nil if value.nil?

    match =
      case value
      when String then allowed.find { |a| a.casecmp?(value) }
      when Integer then allowed[value - 1] if value.between?(1, allowed.size)
      end
    match || raise(ProblemDetails::Malformed)
  end

  def query_string(name)
    value = request.query_parameters[name]
    return nil if value.nil? || value == ""
    raise ProblemDetails::Malformed unless value.is_a?(String) && value.valid_encoding? && !value.include?("\u0000")

    value
  end

  def query_integer(name, default)
    value = query_string(name)
    return default unless value

    number = Integer(value, 10, exception: false)
    raise ProblemDetails::Malformed unless number && INT32.cover?(number)

    number
  end
end
