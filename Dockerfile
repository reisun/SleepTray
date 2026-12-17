FROM debian:bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends mono-devel mono-utils libmono-system-net-http4.0-cil libmono-system-runtime-serialization4.0-cil libmono-system-windows-forms4.0-cil libgdiplus xvfb xauth fonts-dejavu-core tzdata
