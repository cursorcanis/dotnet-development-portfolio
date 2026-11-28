FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npx ng build --configuration production

FROM nginx:1.29-alpine
# The nginx image runs envsubst on templates at startup, so the gateway address is configurable per environment.
COPY nginx.conf /etc/nginx/templates/default.conf.template
ENV GATEWAY_UPSTREAM=http://gateway:8080
COPY --from=build /app/dist/angular/browser /usr/share/nginx/html
EXPOSE 80
