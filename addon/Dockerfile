# Build context is the addon folder. Run scripts/prepare-addon.ps1 first: it builds the app on your
# computer and puts the result in addon/app. Home Assistant machines often have too little memory to
# compile .NET themselves, so the image only copies the finished app.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY app/ ./

# Home Assistant ingress forwards to this port. HTTP_PORTS is used instead of URLS, so ASP.NET Core does not log a
# warning that it is overriding the default ports.
ENV ASPNETCORE_HTTP_PORTS=8099

# Clean up memory sooner, so the add-on stays small on a 1 GB machine (see the garbage collector note in Grubbling.csproj).
ENV DOTNET_GCConserveMemory=5
EXPOSE 8099 8098

ENTRYPOINT ["dotnet", "Grubbling.dll"]
