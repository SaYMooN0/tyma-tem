#!/bin/sh
set -eu
service="$1"
exec dotnet "/app/$service/$service.Application.dll"
