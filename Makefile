# Python handles paths, environment variables, processes, and deletion on every OS.
ifeq ($(OS),Windows_NT)
PYTHON ?= python
else
PYTHON ?= python3
endif

API_PORT ?= 5080
FRONTEND_PORT ?= 5173
# Run at the repository root; from spa/ use make -C .. <target>.
RUNNER = "$(PYTHON)" spa/local.py
PORTS = --api-port $(API_PORT) --frontend-port $(FRONTEND_PORT)

.DEFAULT_GOAL := help
.PHONY: help setup setup-backend setup-frontend run run-backend run-frontend test test-frontend test-tools build clean reset clean-run

help:
	$(RUNNER) help

setup:
	$(RUNNER) setup $(PORTS)

setup-backend:
	$(RUNNER) setup-backend $(PORTS)

setup-frontend:
	$(RUNNER) setup-frontend

run:
	$(RUNNER) run $(PORTS)

run-backend:
	$(RUNNER) run-backend $(PORTS)

run-frontend:
	$(RUNNER) run-frontend $(PORTS)

test:
	$(RUNNER) test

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
