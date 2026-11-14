# Python handles paths, environment variables, processes, and deletion on every OS.
ifeq ($(OS),Windows_NT)
PYTHON ?= python
else
PYTHON ?= python3
endif

DOTNET ?= dotnet
NODE ?= node
DOTNET_TEST_ARGS ?=
PLAYWRIGHT_INSTALL_ARGS ?= chromium
MVC_TEST_ROOT = tests/subapp1testing
MVC_UNIT_PROJECT = $(MVC_TEST_ROOT)/ITPE3200.UnitTests/Subapp1.UnitTests.csproj
MVC_INTEGRATION_PROJECT = $(MVC_TEST_ROOT)/ITPE3200.IntegrationTests/Subapp1.IntegrationTests.csproj
MVC_BROWSER_DIR = $(MVC_TEST_ROOT)/ITPE3200.AcceptanceTests
MVC_BROWSER_PROJECT = $(MVC_BROWSER_DIR)/Subapp1.AcceptanceTests.csproj
SPA_UNIT_PROJECT = tests/subapp2testing/ITPE3200.UnitTests/Subapp2.UnitTests.csproj

API_PORT ?= 5080
FRONTEND_PORT ?= 5173
# Run at the repository root; from spa/ use make -C .. <target>.
RUNNER = "$(PYTHON)" spa/local.py
PORTS = --api-port $(API_PORT) --frontend-port $(FRONTEND_PORT)

.DEFAULT_GOAL := help
.PHONY: help setup setup-backend setup-frontend setup-mvc-browser run run-backend run-frontend test test-spa test-spa-unit test-mvc test-mvc-browser test-frontend test-tools build clean reset clean-run

help:
	$(RUNNER) help

setup:
	$(RUNNER) setup $(PORTS)

setup-backend:
	$(RUNNER) setup-backend $(PORTS)

setup-frontend:
	$(RUNNER) setup-frontend

setup-mvc-browser:
	"$(DOTNET)" build $(MVC_BROWSER_PROJECT)
	"$(NODE)" $(MVC_BROWSER_DIR)/bin/Debug/net10.0/.playwright/package/cli.js install $(PLAYWRIGHT_INSTALL_ARGS)

run:
	$(RUNNER) run $(PORTS)

run-backend:
	$(RUNNER) run-backend $(PORTS)

run-frontend:
	$(RUNNER) run-frontend $(PORTS)

test: test-spa
	$(MAKE) test-mvc

test-spa:
	$(RUNNER) test
	$(MAKE) test-spa-unit

test-spa-unit:
	"$(DOTNET)" test $(SPA_UNIT_PROJECT) $(DOTNET_TEST_ARGS)

# Keep these sequential even with make -j: the projects share MVC build output.
test-mvc:
	"$(DOTNET)" test $(MVC_UNIT_PROJECT) $(DOTNET_TEST_ARGS)
	"$(DOTNET)" test $(MVC_INTEGRATION_PROJECT) $(DOTNET_TEST_ARGS)
	$(MAKE) test-mvc-browser

test-mvc-browser:
	"$(DOTNET)" test $(MVC_BROWSER_PROJECT) $(DOTNET_TEST_ARGS)

test-frontend:
	$(RUNNER) test-frontend

test-tools:
	$(RUNNER) test-tools

build:
	$(RUNNER) build

clean:
	$(RUNNER) clean

reset:
	$(RUNNER) reset $(PORTS)

clean-run:
	$(RUNNER) clean-run $(PORTS)
