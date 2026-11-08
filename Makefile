.PHONY: setup run

setup:
	powershell.exe -NoProfile -ExecutionPolicy Bypass -File spa\backend\local.ps1 -Setup

run:
	powershell.exe -NoProfile -ExecutionPolicy Bypass -File spa\backend\local.ps1
