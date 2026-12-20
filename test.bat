@echo off
cd /d "%~dp0"
py -3 tests\test_conversion.py
exit /b %errorlevel%
