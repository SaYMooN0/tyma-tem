FROM node:24.11.1-bookworm-slim AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build && npm prune --omit=dev

FROM node:24.11.1-bookworm-slim
WORKDIR /app
ENV HOST=0.0.0.0 PORT=3000 NODE_ENV=production
COPY --from=build /app/build ./build
COPY --from=build /app/node_modules ./node_modules
COPY package.json server.mjs hot-proxy.mjs ./
ARG VCS_REF=local
LABEL org.opencontainers.image.revision=$VCS_REF
ENV TTHACK_REVISION=$VCS_REF
USER node
CMD ["node", "server.mjs"]
