// .NET Aspire AppHost — описує всі ресурси застосунку та їхні залежності.
// Одна команда `dotnet run` піднімає API разом із базою і відкриває Dashboard.

var builder = DistributedApplication.CreateBuilder(args);

// --- ВАРІАНТ 1 (увімкнено): наявна БД з Лаб. 01 на локальному SQL Server ------
// Ім'я ресурсу "OrderingDb" ЗБІГАЄТЬСЯ з іменем рядка підключення, який читає
// Project.Api (ConnectionStrings:OrderingDb), тому Aspire передасть його в API
// автоматично — код API змінювати не доведеться.
// Сам рядок лежить у appsettings.json цього проєкту (або в user-secrets).
var orderingDb = builder.AddConnectionString("OrderingDb");

// --- ВАРІАНТ 2 (закоментовано): SQL Server у контейнері ----------------------
// База в контейнері створюється порожньою — застосуйте до неї schema.sql,
// procedures.sql і seed.sql з Лаб. 01 (рядок підключення видно в Dashboard).
//
// var sql = builder.AddSqlServer("sql")
//                  .WithLifetime(ContainerLifetime.Persistent)
//                  .WithDataVolume("electroshop-ordering-data");
// var orderingDb = sql.AddDatabase("OrderingDb", databaseName: "ElectroShop_Ordering");

builder.AddProject<Projects.ElectroShop_Ordering_Api>("ordering-api")
       .WithReference(orderingDb)        // → ConnectionStrings__OrderingDb в API
       .WithExternalHttpEndpoints();

builder.Build().Run();
