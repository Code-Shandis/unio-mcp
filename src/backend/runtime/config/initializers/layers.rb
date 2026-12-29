# frozen_string_literal: true

module Domain; end
module UseCases; end
module Adapters; end

{ "app/domain" => Domain, "app/use_cases" => UseCases, "app/adapters" => Adapters }.each do |dir, namespace|
  path = Rails.root.join(dir).to_s
  ActiveSupport::Dependencies.autoload_paths.delete(path)
  Rails.autoloaders.main.push_dir(path, namespace: namespace)
end
