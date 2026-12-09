# ---- Etapa 1: build ----
FROM node:20-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci --include=dev

COPY . .
# URL pública de la API tal como la verá el navegador (https://api.tudominio.com).
# Obligatoria: sin ella el frontend llamaría a /api de su propio dominio.
ARG API_ORIGIN
RUN case "$API_ORIGIN" in \
      http://*|https://*) ;; \
      *) echo "Falta API_ORIGIN (p. ej. --build-arg API_ORIGIN=https://api.tudominio.com)" >&2; exit 1 ;; \
    esac \
 && npm run build:prod -- --define "ZEZAME_API_ORIGIN='${API_ORIGIN}'"

# ---- Etapa 2: runtime ----
FROM node:20-alpine AS final
WORKDIR /app

ENV NODE_ENV=production
ENV PORT=4000

COPY --from=build /app/package.json ./package.json
COPY --from=build /app/package-lock.json ./package-lock.json
COPY --from=build /app/dist ./dist

RUN npm ci --omit=dev

EXPOSE 4000

CMD ["node", "dist/zezame-frontend/server/server.mjs"]