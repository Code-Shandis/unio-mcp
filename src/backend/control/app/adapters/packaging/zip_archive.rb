# frozen_string_literal: true

require "zip"
require "json"
require "stringio"

module Adapters
  module Packaging
    # Reads an uploaded zip into memory with hard limits on entry count and expanded size.
    class ZipArchive
      MAX_ENTRIES = 500
      MAX_BYTES = 20 * 1024 * 1024

      # Returns [files, manifest] or nil when the archive cannot be read safely.
      def read(bytes)
        files = {}
        total = 0
        Zip::File.open_buffer(StringIO.new(bytes)) do |zip|
          return nil if zip.size > MAX_ENTRIES

          zip.each do |entry|
            next if entry.directory?
            return nil if files.key?(entry.name)

            # Sizes are counted while reading: the sizes declared in the archive are not trusted.
            content = entry.get_input_stream { |io| io.read(MAX_BYTES - total + 1) }.to_s
            total += content.bytesize
            return nil if total > MAX_BYTES

            files[entry.name] = content.b
          end
        end
        manifest = JSON.parse(files.fetch("manifest.json").dup.force_encoding(Encoding::UTF_8))
        [ files, manifest ]
      rescue Zip::Error, JSON::ParserError, KeyError, EncodingError, Zlib::Error
        nil
      end
    end
  end
end
