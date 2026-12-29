# frozen_string_literal: true

threads_count = Integer(ENV.fetch("RAILS_MAX_THREADS", "8"))
threads threads_count, threads_count
port Integer(ENV.fetch("PORT", "8080"))
environment ENV.fetch("RAILS_ENV", "development")
http_content_length_limit 1_048_576 # requests are small JSON documents
