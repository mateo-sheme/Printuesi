
# Ubuntu LTS base
FROM ubuntu:24.04

# Avoid interactive installation prompts
ENV DEBIAN_FRONTEND=noninteractive

# Install CUPS and the Epson driver's base dependencies
RUN apt-get update && \
    apt-get install -y --no-install-recommends \
        cups \
        cups-client \
        cups-filters \
        libcupsimage2t64 \
        ca-certificates && \
    rm -rf /var/lib/apt/lists/*

# Copy the Epson installation package
COPY epson-driver.deb /tmp/epson-driver.deb

# Install Epson driver, resolving package dependencies

# Install Epson driver without restarting CUPS during build

# Install Epson driver without restarting CUPS during build
RUN set -eu; \
    dpkg-divert --local --rename --add /usr/bin/systemctl; \
    printf '%s\n' \
      '#!/bin/sh' \
      'if [ "$1" = "restart" ] && [ "$2" = "cups" ]; then' \
      '  echo "CUPS restart deferred during Docker build"' \
      '  exit 0' \
      'fi' \
      'echo "Unsupported systemctl call: $*" >&2' \
      'exit 1' \
      > /usr/bin/systemctl; \
    chmod +x /usr/bin/systemctl; \
    mkdir -p /usr/share/ppd; \
    apt-get update; \
    apt-get install -y --no-install-recommends \
      /tmp/epson-driver.deb; \
    rm -f /usr/bin/systemctl; \
    dpkg-divert --local --rename --remove /usr/bin/systemctl; \
    dpkg-query -W -f='${Status}\n' \
      epson-inkjet-printer-cw-c6000c6500 \
      | grep -qx 'install ok installed'; \
    test -L /usr/share/ppd/epson-inkjet-printer-cw-c6000c6500; \
    rm -rf /var/lib/apt/lists/* /tmp/epson-driver.deb


# Preserve our working Epson printer PPD
RUN mkdir -p /opt/printuesi
COPY EpsonLabel.ppd /opt/printuesi/EpsonLabel.ppd

# Confirm Epson filter was installed

RUN set -eu; \
    conf=/etc/cups/cupsd.conf; \
    grep -q '^Listen localhost:631$' "$conf"; \
    sed -i 's/^Listen localhost:631$/Port 631/' "$conf"; \
    sed -i '/^<Location \/>$/a\  Allow @LOCAL' "$conf"; \
    printf '\nServerAlias cups\n' >> "$conf"; \
    /usr/sbin/cupsd -t

COPY entrypoint.sh /usr/local/bin/entrypoint.sh

# Convert Windows CRLF line endings to Linux LF.
# Make the script executable.
# Check Bash syntax during image construction.

RUN sed -i 's/\r$//' /usr/local/bin/entrypoint.sh && \
    chmod +x /usr/local/bin/entrypoint.sh && \
    bash -n /usr/local/bin/entrypoint.sh

# CUPS IPP port (container metadata only)
EXPOSE 631

# Run the CUPS daemon in the foreground
ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]