# NOTE: in AWS this app is served as static files from S3 + CloudFront
# (see explain/02-aws-deployment-map.md, Phase 3/8) - there is no frontend
# container in production. This image exists only so you can build and run
# the production build locally/in docker-compose to sanity-check it before
# syncing dist/ to S3.

FROM node:22-alpine AS build
WORKDIR /app

COPY package.json package-lock.json* ./
RUN npm ci

COPY . .
RUN npm run build

FROM nginx:alpine AS runtime
COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
