FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
# Optional map tile provider for production (defaults to OpenStreetMap).
ARG VITE_MAP_TILES=
ARG VITE_MAP_ATTRIBUTION=
ENV VITE_MAP_TILES=$VITE_MAP_TILES VITE_MAP_ATTRIBUTION=$VITE_MAP_ATTRIBUTION
RUN npm run build

FROM nginx:alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
