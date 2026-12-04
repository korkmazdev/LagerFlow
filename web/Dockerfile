FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npx ng build --configuration production

# unprivileged nginx image -> runs as non-root on port 8080
FROM nginxinc/nginx-unprivileged:1.27-alpine
# the nginx entrypoint fills in ${...} from env vars and writes conf.d/default.conf
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
ENV NGINX_ENTRYPOINT_LOCAL_RESOLVERS=1 \
    API_UPSTREAM=http://api:8080
COPY --from=build /app/dist/lagerflow-web/browser /usr/share/nginx/html
