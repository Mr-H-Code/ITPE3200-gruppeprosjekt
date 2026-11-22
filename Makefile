# Python handles paths, environment variables, processes, and deletion on every OS.
ifeq ($(OS),Windows_NT)
PYTHON ?= python
else
PYTHON ?= python3
endif

DOTNET ?= dotnet
NODE ?= node
export SPA_TEST_NODE ?= $(NODE)
DOTNET_TEST_ARGS ?=
PLAYWRIGHT_INSTALL_ARGS ?= chromium
MVC_PROJECT = mvc/ITPE3200.Web/ITPE3200.Web.csproj
MVC_TEST_ROOT = tests/subapp1testing
MVC_UNIT_PROJECT = $(MVC_TEST_ROOT)/ITPE3200.UnitTests/Subapp1.UnitTests.csproj
MVC_INTEGRATION_PROJECT = $(MVC_TEST_ROOT)/ITPE3200.IntegrationTests/Subapp1.IntegrationTests.csproj
MVC_BROWSER_DIR = $(MVC_TEST_ROOT)/ITPE3200.AcceptanceTests
MVC_BROWSER_PROJECT = $(MVC_BROWSER_DIR)/Subapp1.AcceptanceTests.csproj
SPA_TEST_ROOT = tests/subapp2testing
SPA_UNIT_PROJECT = $(SPA_TEST_ROOT)/ITPE3200.UnitTests/Subapp2.UnitTests.csproj
SPA_INTEGRATION_PROJECT = $(SPA_TEST_ROOT)/ITPE3200.IntegrationTests/Subapp2.IntegrationTests.csproj
SPA_BROWSER_DIR = $(SPA_TEST_ROOT)/ITPE3200.AcceptanceTests
SPA_BROWSER_PROJECT = $(SPA_BROWSER_DIR)/Subapp2.AcceptanceTests.csproj

API_PORT ?= 5080
FRONTEND_PORT ?= 5173
# Run at the repository root; from spa/ use make -C .. <target>.
RUNNER = "$(PYTHON)" spa/local.py
SUITE_RUNNER = "$(PYTHON)" -B tests/run_suite.py --dotnet "$(DOTNET)" \
	--spa-unit-project "$(SPA_UNIT_PROJECT)" --spa-integration-project "$(SPA_INTEGRATION_PROJECT)" \
	--spa-browser-project "$(SPA_BROWSER_PROJECT)" --mvc-unit-project "$(MVC_UNIT_PROJECT)" \
	--mvc-integration-project "$(MVC_INTEGRATION_PROJECT)" --mvc-browser-project "$(MVC_BROWSER_PROJECT)"
PORTS = --api-port $(API_PORT) --frontend-port $(FRONTEND_PORT)

.DEFAULT_GOAL := help
.PHONY: help setup run build clean reset clean-run setup-backend setup-frontend run-backend run-frontend \
	setup-mvc run-mvc build-mvc clean-mvc reset-mvc clean-run-mvc setup-mvc-browser \
	setup-spa run-spa build-spa clean-spa reset-spa clean-run-spa setup-spa-browser \
	setup-spa-backend setup-spa-frontend run-spa-backend run-spa-frontend \
	test test-spa test-spa-unit test-spa-integration test-spa-browser test-mvc test-mvc-browser test-frontend test-tools

help:
	$(RUNNER) help

# The original unqualified development commands belong to the SPA.
setup: setup-spa
run: run-spa
build: build-spa
clean: clean-spa
reset: reset-spa
clean-run: clean-run-spa
setup-backend: setup-spa-backend
setup-frontend: setup-spa-frontend
run-backend: run-spa-backend
run-frontend: run-spa-frontend

setup-mvc: build-mvc

build-mvc:
	"$(DOTNET)" build "$(MVC_PROJECT)"

clean-mvc:
	"$(DOTNET)" clean "$(MVC_PROJECT)"

run-mvc reset-mvc clean-run-mvc:
	$(RUNNER) $@ --dotnet "$(DOTNET)"

setup-spa:
	$(RUNNER) setup $(PORTS)

setup-spa-backend:
	$(RUNNER) setup-backend $(PORTS)

setup-spa-frontend:
	$(RUNNER) setup-frontend

setup-mvc-browser:
	"$(DOTNET)" build $(MVC_BROWSER_PROJECT)
	"$(NODE)" $(MVC_BROWSER_DIR)/bin/Debug/net10.0/.playwright/package/cli.js install $(PLAYWRIGHT_INSTALL_ARGS)

setup-spa-browser:
	"$(DOTNET)" build "$(SPA_BROWSER_PROJECT)"
	"$(NODE)" "$(SPA_BROWSER_DIR)/bin/Debug/net10.0/.playwright/package/cli.js" install $(PLAYWRIGHT_INSTALL_ARGS)

run-spa:
	$(RUNNER) run $(PORTS)

run-spa-backend:
	$(RUNNER) run-backend $(PORTS)

run-spa-frontend:
	$(RUNNER) run-frontend $(PORTS)

test:
	$(SUITE_RUNNER) --scope all -- $(DOTNET_TEST_ARGS)

test-spa:
	$(SUITE_RUNNER) --scope spa -- $(DOTNET_TEST_ARGS)

test-spa-unit:
	"$(DOTNET)" test $(SPA_UNIT_PROJECT) $(DOTNET_TEST_ARGS)

test-spa-integration:
	"$(DOTNET)" test "$(SPA_INTEGRATION_PROJECT)" $(DOTNET_TEST_ARGS)

test-spa-browser:
	"$(DOTNET)" test "$(SPA_BROWSER_PROJECT)" $(DOTNET_TEST_ARGS)

test-mvc:
	$(SUITE_RUNNER) --scope mvc -- $(DOTNET_TEST_ARGS)

test-mvc-browser:
	"$(DOTNET)" test $(MVC_BROWSER_PROJECT) $(DOTNET_TEST_ARGS)

test-frontend:
	$(RUNNER) test-frontend

test-tools:
	$(RUNNER) test-tools

build-spa:
	$(RUNNER) build

clean-spa:
	$(RUNNER) clean

reset-spa:
	$(RUNNER) reset $(PORTS)

clean-run-spa:
	$(RUNNER) clean-run $(PORTS)
