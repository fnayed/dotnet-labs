# Лабораторні роботи — Розробка додатків на платформі .NET

Один репозиторій на весь курс. Кожна лабораторна — **окрема гілка**;
гілка не зливається в `main`, поки роботу не прийнято.

| Лаба | Гілка | Тема |
|---|---|---|
| №01 | [`lab-01`](../../tree/lab-01) | Проєктування баз даних для мікросервісної архітектури (SQL + Dapper, SQL + EF Core, MongoDB) |
| №02 | [`lab-02`](../../tree/lab-02) | Тришарова архітектура на ADO.NET та Dapper (DAL → BLL → Web/API, Unit of Work, Aspire) |
| №03 | [`lab-03`](../../tree/lab-03) | Тришарова архітектура на EF Core (Code First, Repository/UoW, специфікації) |
| №04 | [`lab-04`](../../tree/lab-04) | Clean Architecture, CQRS з MediatR і MongoDB (Value Objects, pipeline behaviors) |
| №05 | [`lab-05`](../../tree/lab-05) | Мікросервісна платформа на .NET Aspire: AppHost, ServiceDefaults, YARP Gateway, Aggregator, OpenTelemetry |
| №06 | [`lab-06`](../../tree/lab-06) | gRPC та кешування: Redis, дворівневий кеш L1/L2, .proto-контракти, Aggregator на gRPC |
| №07 | [`lab-07`](../../tree/lab-07) | Резильєнтність, бізнес-метрики та health checks (Polly, Meter API, liveness/readiness) |
| №08 | [`lab-08`](../../tree/lab-08) | Асинхронна подієва архітектура з RabbitMQ (domain events, DLQ, ідемпотентність) |
| №09 | [`lab-09`](../../tree/lab-09) | Автентифікація та авторизація: ASP.NET Identity + JWT, Duende IdentityServer, Keycloak + Pulumi |

Гілка `main` містить лише цей опис і каркас репозиторію: завдяки цьому діапазон
комітів кожної лабораторної (від точки відгалуження до останнього коміту гілки)
містить тільки роботу з цієї лабораторної.
