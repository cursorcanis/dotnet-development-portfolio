FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
ARG VITE_GATEWAY_URL=http://localhost:8080
ENV VITE_GATEWAY_URL=$VITE_GATEWAY_URL
RUN npm run build

FROM nginx:1.29-alpine
# The nginx image runs envsubst on templates at startup, so the gateway address is configurable per environment.
COPY nginx.conf /etc/nginx/templates/default.conf.template
ENV GATEWAY_UPSTREAM=http://gateway:8080
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
