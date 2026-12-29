# frozen_string_literal: true

module Adapters
  module Gateway
    # MCP over a child process's stdin/stdout. No shell (arguments are passed as a list), an explicit working
    # directory, and ONLY the given environment: the child never sees the runtime's settings or signing key.
    class StdioTransport
      MAX_BYTES = 4 * 1024 * 1024
      CREDENTIAL_ENV_VAR = "UNIO_MCP_CREDENTIAL"
      SHUTDOWN_GRACE = 3

      attr_writer :protocol_version
      attr_reader :pid

      def self.child_environment(inherit, secret, current = ENV.to_h)
        environment = current.slice(*inherit)
        environment[CREDENTIAL_ENV_VAR] = secret if secret
        environment
      end

      def initialize(command:, arguments:, environment:, directory:)
        child_in, @stdin = IO.pipe
        @stdout, child_out = IO.pipe
        @buffer = +"".b
        @pid = Process.spawn(environment, [ command, command ], *arguments,
          unsetenv_others: true, chdir: directory, pgroup: true,
          in: child_in, out: child_out, err: File::NULL, close_others: true)
      rescue StandardError
        [ @stdin, @stdout ].each { |io| io&.close }
        raise
      ensure
        child_in&.close
        child_out&.close
      end

      def notify(message)
        @stdin.write("#{JSON.generate(message)}\n")
        @stdin.flush
      rescue Errno::EPIPE
        raise McpClient::Error, "The process exited before the message could be sent."
      end

      def request(message)
        notify(message)
        loop do
          incoming = parse(read_line)
          next unless incoming

          if incoming.key?("method")
            answer(incoming) if incoming.key?("id")
          elsif incoming["id"] == message[:id]
            return incoming
          end
        end
      end

      def close
        @stdin.close unless @stdin.closed?
        reaped = wait(SHUTDOWN_GRACE)
        signal("KILL") # the whole group, including anything the server started
        Process.wait(@pid) unless reaped
        @stdout.close unless @stdout.closed?
      rescue Errno::ECHILD, IOError
        nil
      end

      private

      def answer(request)
        reply = request["method"] == "ping" ? { result: {} } : { error: { code: -32_601, message: "Method not found" } }
        notify({ jsonrpc: "2.0", id: request["id"] }.merge(reply))
      end

      def read_line
        until (index = @buffer.index("\n"))
          raise McpClient::Error, "The server response is too large." if @buffer.bytesize > MAX_BYTES

          @buffer << @stdout.readpartial(65_536)
        end
        @buffer.slice!(0, index + 1)
      rescue EOFError
        raise McpClient::Error, "The process closed its output before answering."
      end

      # Non-JSON lines (stray logging on stdout) are ignored.
      def parse(line)
        message = JSON.parse(line.force_encoding(Encoding::UTF_8).scrub)
        message if message.is_a?(Hash)
      rescue JSON::ParserError
        nil
      end

      def wait(seconds)
        deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + seconds
        loop do
          return true if Process.wait(@pid, Process::WNOHANG)
          return false if Process.clock_gettime(Process::CLOCK_MONOTONIC) > deadline

          sleep 0.05
        end
      end

      def signal(name)
        Process.kill(name, -@pid)
      rescue Errno::ESRCH, Errno::EPERM
        nil
      end
    end
  end
end
