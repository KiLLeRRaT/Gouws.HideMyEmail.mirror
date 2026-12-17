#!/bin/bash
set -e

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
cd "$SCRIPT_DIR"

PUSH_IMAGES=false
if [[ "$1" == "--push-images" ]]; then
	PUSH_IMAGES=true
fi

# Image name without a tag, e.g. registry.example.org/gouws.hidemyemail. Unset builds a local-only
# image and skips the push.
CAN_PUSH=true
if [[ -z "$HIDEMYEMAIL_IMAGE" ]]; then
	if $PUSH_IMAGES; then
		echo "--push-images needs HIDEMYEMAIL_IMAGE, e.g. registry.example.org/gouws.hidemyemail" >&2
		exit 1
	fi
	CAN_PUSH=false
	HIDEMYEMAIL_IMAGE=gouws.hidemyemail
fi
export HIDEMYEMAIL_IMAGE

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

# Build container (--pull picks up patched .NET base images)
sudo -E docker compose build --pull

if $PUSH_IMAGES; then
	# Push image and exit
	sudo docker push "$HIDEMYEMAIL_IMAGE":"$GITVERSION_SEMVER"
	echo ""
	echo "Done. Images pushed:"
	sudo docker images | grep -F "$HIDEMYEMAIL_IMAGE" | head -10
	exit 0
fi

# Push image to registry?
if $CAN_PUSH; then
	read -p "Push images to registry? (y/n) " -n 1 -r
	echo
	if [[ $REPLY =~ ^[Yy]$ ]]; then
		sudo docker push "$HIDEMYEMAIL_IMAGE":"$GITVERSION_SEMVER"
	fi
else
	echo "HIDEMYEMAIL_IMAGE is not set, skipping the push."
fi

# Start containers?
read -p "Start containers with docker compose? (y/n) " -n 1 -r
echo
if [[ $REPLY =~ ^[Yy]$ ]]; then
	sudo -E docker compose up -d --force-recreate
fi

echo ""
echo "Done. Images tagged:"
sudo docker images | grep -F "$HIDEMYEMAIL_IMAGE" | head -10
