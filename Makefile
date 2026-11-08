.PHONY: setup run

setup:
	python spa\backend\local.py --setup

run:
	python spa\backend\local.py
