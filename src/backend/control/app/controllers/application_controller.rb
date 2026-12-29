# frozen_string_literal: true

class ApplicationController < ActionController::API
  include ProblemDetails

  private

  def container = Rails.configuration.x.container
end
