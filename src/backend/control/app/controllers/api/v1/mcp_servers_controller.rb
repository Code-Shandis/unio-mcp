# frozen_string_literal: true

module Api
  module V1
    class McpServersController < BaseController
      include RequestBinding

      Model = Domain::McpServer

      def index
        query = UseCases::McpServers::ListQuery.new(
          search: query_string("search"),
          environment: enum_value(query_string("environment"), Model::ENVIRONMENTS),
          status: enum_value(query_string("status"), Model::STATUSES),
          sort: query_string("sort"),
          page: query_integer("page", 1),
          page_size: query_integer("pageSize", 25))
        render_result container.list_servers.call(tenant_id:, query:)
      end

      def show
        return head(:not_found) unless server_id

        render_result container.get_server.call(tenant_id:, id: server_id)
      end

      def create
        return head(:unsupported_media_type) unless request.media_type.to_s.match?(%r{\Aapplication/(.+\+)?json\z})

        result = container.register_server.call(tenant_id:, command: register_command(json_body))
        render_result result, success: lambda { |dto|
          response.set_header("Location", "/api/v1/mcp-servers/#{dto['id']}")
          render json: dto, status: :created
        }
      end

      def enable = set_enabled(true)
      def disable = set_enabled(false)

      def destroy
        return head(:not_found) unless server_id

        result = container.delete_server.call(tenant_id:, id: server_id)
        render_result result, success: ->(_) { head :no_content }
      end

      private

      def set_enabled(enabled)
        return head(:not_found) unless server_id

        render_result container.set_server_enabled.call(tenant_id:, id: server_id, enabled:)
      end

      def register_command(body)
        UseCases::McpServers::RegisterCommand.new(
          name: string_field(body, "name"),
          description: string_field(body, "description"),
          transport: enum_value(body["transport"], Model::TRANSPORTS),
          environment: enum_value(body["environment"], Model::ENVIRONMENTS),
          endpoint: string_field(body, "endpoint"),
          command: string_field(body, "command"),
          arguments: string_list_field(body, "arguments"),
          group: string_field(body, "group"),
          tags: string_list_field(body, "tags"),
          connect_timeout_seconds: integer_field(body, "connectTimeoutSeconds", 15),
          max_retries: integer_field(body, "maxRetries", 3),
          credential_secret_ref: string_field(body, "credentialSecretRef"))
      end
    end
  end
end
