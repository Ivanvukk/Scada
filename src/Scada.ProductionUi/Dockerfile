# SDS-PUI-02 — Build dist with the root npm workspace
# Build from the repository root: docker build -f src/Scada.ProductionUi/Dockerfile .
FROM node:22-alpine AS build
WORKDIR /repo
COPY package.json package-lock.json ./
COPY src/Scada.UiShared/package.json src/Scada.UiShared/
COPY src/Scada.ManagementService/ui/package.json src/Scada.ManagementService/ui/
COPY src/Scada.ProductionUi/package.json src/Scada.ProductionUi/
RUN npm ci
COPY src/Scada.UiShared/tsconfig.json src/Scada.UiShared/
COPY src/Scada.UiShared/src src/Scada.UiShared/src
COPY src/Scada.ProductionUi/index.html src/Scada.ProductionUi/tsconfig.json src/Scada.ProductionUi/vite.config.ts src/Scada.ProductionUi/
COPY src/Scada.ProductionUi/public src/Scada.ProductionUi/public
COPY src/Scada.ProductionUi/src src/Scada.ProductionUi/src
RUN npm run build --workspace scada-production-ui

# SDS-PUI-02, SDS-PUI-23 — nginx serves dist, a site replaces /usr/share/nginx/html/config.json
FROM nginx:alpine
COPY src/Scada.ProductionUi/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /repo/src/Scada.ProductionUi/dist /usr/share/nginx/html
