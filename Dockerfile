# Official Local Notion Docker
# Build with: docker build --platform linux/amd64 -t local-notion .
FROM mcr.microsoft.com/dotnet/sdk:11.0.100-resolute AS build
ARG VERSION=dev
ARG BUILD_NUMBER=0
ARG VCS_REF=
WORKDIR /src
# Framework libraries restore from the exact public NuGet.org release selected in Directory.Build.props.
COPY global.json NuGet.Config Version.props Directory.Build.props Directory.Build.targets ./
COPY build/Sphere10.Framework.References.targets build/
COPY LICENSE COPYRIGHT COPYING.EXCEPTION ./
COPY assets/branding/local-notion.ico assets/branding/
COPY LocalNotion.CLI/LocalNotion.CLI.csproj LocalNotion.CLI/
COPY LocalNotion.Core/LocalNotion.Core.csproj LocalNotion.Core/
# "restore -r" sets RuntimeIdentifiers, not the RuntimeIdentifier that switches on the CLI's ReadyToRun publish default,
# so request ReadyToRun explicitly or the restore omits the Crossgen2 pack that the --no-restore publish needs.
RUN env -u VERSION dotnet restore LocalNotion.CLI/LocalNotion.CLI.csproj -r linux-x64 -p:Configuration=Release -p:PublishReadyToRun=true -p:BuildRevision=0
COPY LocalNotion.CLI/ LocalNotion.CLI/
COPY LocalNotion.Core/ LocalNotion.Core/
# JSON polymorphism uses reflection, so trimming must remain disabled.
# Copy the complete publish output, including native dependencies.
RUN set --; \
    if [ -n "$VERSION" ] && [ "$VERSION" != dev ]; then set -- "$@" "-p:ReleaseVersion=$VERSION"; fi; \
    if [ -n "$VCS_REF" ] && [ "$VCS_REF" != unknown ]; then set -- "$@" "-p:SourceRevisionId=$VCS_REF"; fi; \
    env -u VERSION dotnet publish LocalNotion.CLI/LocalNotion.CLI.csproj \
    -c Release -r linux-x64 --self-contained true --no-restore \
    -p:PublishSingleFile=true \
    -p:DebugType=None -p:DebugSymbols=false -p:BuildRevision=0 "-p:BuildNumber=$BUILD_NUMBER" "$@" -o /out

FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute
ARG VERSION=dev
ARG VCS_REF=unknown
ARG BUILD_NUMBER=0
LABEL org.opencontainers.image.title="Official Local Notion Docker" \
      org.opencontainers.image.description="The official Local Notion CLI for Notion backups, synchronization, and HTML export." \
      org.opencontainers.image.source="https://github.com/Sphere10/LocalNotion" \
      org.opencontainers.image.url="https://sphere10.com/products/localnotion" \
      com.sphere10.localnotion.portable-paths="1" \
      com.sphere10.localnotion.build-number="${BUILD_NUMBER}" \
      org.opencontainers.image.vendor="Sphere10" \
      org.opencontainers.image.licenses="GPL-3.0-or-later" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${VCS_REF}"
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates git openssh-client \
    && rm -rf /var/lib/apt/lists/*
ENV HOME=/var/lib/localnotion
# The user secrets (Notion API key and token_v2) live in the state volume, so they survive a rebuild or a newer image.
ENV SPHERE10_USER_SECRETS_FILE=/var/lib/localnotion/user_secrets.dat
# Container Git uses OpenSSH even when a Windows repository selects Plink.
ENV GIT_SSH_COMMAND=ssh GIT_SSH_VARIANT=ssh
# OpenSSH finds ~/.ssh from the account database, not just the HOME variable.
RUN usermod --home /var/lib/localnotion app
RUN mkdir -p /repo "$HOME/.local/share" \
    && chown -R app:app /repo "$HOME"
# A container started without a mount still keeps its state in a Docker volume rather than its own layer. Declared after the folder is
# made and owned, because later build steps cannot change a volume's content.
VOLUME /var/lib/localnotion
COPY --from=build /out/ /opt/localnotion/
COPY docker/entrypoint.sh /usr/local/bin/localnotion-entrypoint
RUN ln -s /opt/localnotion/localnotion /usr/local/bin/localnotion \
    && chmod 755 /usr/local/bin/localnotion-entrypoint
USER app
WORKDIR /repo
STOPSIGNAL SIGINT
ENTRYPOINT ["/usr/local/bin/localnotion-entrypoint"]
CMD ["--help"]
