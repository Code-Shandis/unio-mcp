# frozen_string_literal: true

require "test_helper"

# Static checks of the dependency direction (domain <- use cases <- adapters/controllers) and the plane boundary.
class DependencyRulesTest < ActiveSupport::TestCase
  BACKEND = Rails.root.parent

  def references(directory, pattern)
    Dir[BACKEND.join(directory, "**/*.rb").to_s].flat_map do |file|
      File.readlines(file).reject { |l| l.lstrip.start_with?("#") }
        .grep(pattern).map { |line| "#{file.delete_prefix(BACKEND.to_s)}: #{line.strip}" }
    end
  end

  test "the domain depends on nothing outside itself" do
    assert_empty references("control/app/domain", /ActiveRecord|ActionController|Redis|Bunny|Rails\b|UseCases|Adapters|\w+Record\b|UnioPlatform/)
    assert_empty references("runtime/app/domain", /ActiveRecord|Bunny|Rails\b|UseCases|Adapters|\w+Record\b|UnioPlatform/)
  end

  test "use cases reach infrastructure only through injected ports" do
    assert_empty references("control/app/use_cases", /ActiveRecord|ActionController|Redis|Bunny|Rails\b|Adapters|\w+Record\b/)
    assert_empty references("runtime/app/use_cases", /ActiveRecord|Bunny|Rails\b|Adapters|\w+Record\b/)
  end

  test "adapters do not depend on the delivery layer" do
    assert_empty references("control/app/adapters", /Controller\b/)
  end

  test "controllers do not query the database" do
    assert_empty references("control/app/controllers", /\w+Record\.(where|find|create|insert|update|delete)/)
  end

  test "contracts depend on no other UNIO code and no framework" do
    assert_empty references("gems/unio_contracts/lib", /UnioPlatform|ActiveRecord|Rails\b|Bunny|Domain::|Adapters::/)
  end

  test "the planes share only the contracts and platform gems" do
    assert_empty references("runtime/app", /McpServerRecord|RuntimeServerStateRecord|ControlInboxRecord|Domain::McpServer\b|UseCases::McpServers/)
    assert_empty references("control/app", /ServerConfigRecord|Adapters::Gateway|RunProbeCycle|ApplyServerConfig/)
    refute_match(%r{\.\./runtime}, File.read(BACKEND.join("control/Gemfile")))
    refute_match(%r{\.\./control}, File.read(BACKEND.join("runtime/Gemfile")))
  end

  test "the runtime persists to its own schema only" do
    assert_match(/schema_search_path: runtime$/, File.read(BACKEND.join("runtime/config/database.yml")))
    assert_empty references("runtime/app", /\bpublic\./)
  end

  test "every tenant-owned table has forced row level security" do
    tables = ActiveRecord::Base.connection.select_values(<<~SQL)
      SELECT c.table_name FROM information_schema.columns c
      WHERE c.table_schema = 'public' AND c.column_name = 'tenant_id' AND c.table_name <> 'outbox_message'
    SQL
    assert_equal 6, tables.size
    tables.each do |table|
      forced = ActiveRecord::Base.connection.select_rows(
        "SELECT relrowsecurity, relforcerowsecurity FROM pg_class WHERE oid = 'public.#{table}'::regclass").first
      assert_equal [ true, true ], forced, table
    end
  end
end
