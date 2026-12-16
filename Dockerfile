FROM debian:bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends mono-mcs libmono-system-windows-forms4.0-cil libgdiplus xvfb xauth fonts-dejavu-core tzdata
