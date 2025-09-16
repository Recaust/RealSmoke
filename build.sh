# before calling this script run: export $VINTAGE_STORY=/path/to/vintagestory

# cleanup

rm -rf ./CakeBuild/bin
rm -rf ./CakeBuild/obj
rm -rf ./RealSmoke/bin
rm -rf ./RealSmoke/obj
rm -rf ./Releases


# build

dotnet run --project ./CakeBuild/CakeBuild.csproj -- "$@"
