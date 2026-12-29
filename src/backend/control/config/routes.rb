# frozen_string_literal: true

Rails.application.routes.draw do
  get "health/live", to: "ops#live"
  get "health/ready", to: "ops#ready"
  get "metrics", to: "ops#metrics"
  get "openapi/v1.json", to: "ops#openapi", format: false

  post "dev/token", to: "dev_tokens#create"

  namespace :api do
    namespace :v1 do
      get "mcp-servers", to: "mcp_servers#index"
      post "mcp-servers", to: "mcp_servers#create"
      get "mcp-servers/:id", to: "mcp_servers#show"
      post "mcp-servers/:id/enable", to: "mcp_servers#enable"
      post "mcp-servers/:id/disable", to: "mcp_servers#disable"
      delete "mcp-servers/:id", to: "mcp_servers#destroy"

      post "agent-packages", to: "agent_packages#create"
      get "agent-packages/:id", to: "agent_packages#show"
      post "agent-packages/:id/deployments", to: "agent_packages#deploy"
      post "agent-packages/:id/deployments/:deployment_id/approve", to: "agent_packages#approve"

      get "runtime/status", to: "runtime#summary"
      get "runtime/servers", to: "runtime#servers"
      get "runtime/servers/:id/catalog", to: "runtime#catalog"
    end
  end

  match "*unmatched", to: "ops#not_found", via: :all
end
