#!/bin/bash
set -e

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
cd "$SCRIPT_DIR"

PUSH_IMAGES=false
if [[ "$1" == "--push-images" ]]; then
	PUSH_IMAGES=true
fi

IMAGE=gouws.hidemyemail

# Calculate version from GitVersion
GITVERSION_CLI="dotnet --roll-forward Major $HOME/.nuget/packages/gitversion.msbuild/6.8.2/tools/net10.0/gitversion.dll"
export GITVERSION_SEMVER=$($GITVERSION_CLI . -showvariable SemVer 2>/dev/null)
export GITVERSION_INFORMATIONALVERSION=$($GITVERSION_CLI . -showvariable InformationalVersion 2>/dev/null)
if [[ -z "$GITVERSION_SEMVER" ]]; then
	echo "GitVersion returned no SemVer. Is there at least one commit, and is GitVersion.MsBuild" >&2
	echo "6.8.2 restored (dotnet restore src/Gouws.HideMyEmail.slnx)?" >&2
	exit 1
fi
echo "Building version: $GITVERSION_SEMVER"
echo "Informational:    $GITVERSION_INFORMATIONALVERSION"

# Build container
sudo -E docker compose build

# Tag image with version
sudo docker tag "$IMAGE":"$GITVERSION_SEMVER" "$IMAGE":latest

if $PUSH_IMAGES; then
	# Push image and exit
	sudo docker push "$IMAGE":"$GITVERSION_SEMVER"
	sudo docker push "$IMAGE":latest
	echo ""
	echo "Done. Images pushed:"
	sudo docker images | grep gouws.hidemyemail | head -10
	exit 0
fi

# Push image to registry?
read -p "Push images to registry? (y/n) " -n 1 -r
echo
if [[ $REPLY =~ ^[Yy]$ ]]; then
	sudo docker push "$IMAGE":"$GITVERSION_SEMVER"
	sudo docker push "$IMAGE":latest
fi

# Start containers?
read -p "Start containers with docker compose? (y/n) " -n 1 -r
echo
if [[ $REPLY =~ ^[Yy]$ ]]; then
	sudo -E docker compose up -d --force-recreate
fi

echo ""
echo "Done. Images tagged:"
sudo docker images | grep gouws.hidemyemail | head -10
