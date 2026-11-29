# Pulumi: provisioning Keycloak

```bash
# один раз
pulumi login --local
pulumi stack init dev

# admin credentials для provisioning (у секрети стеку, не в код)
pulumi config set keycloak:url http://localhost:8080
pulumi config set keycloak:clientId admin-cli
pulumi config set keycloak:username admin
pulumi config set --secret keycloak:password admin123

pulumi preview      # перевірити перелік ресурсів
pulumi up           # створити
pulumi stack output # RealmUrl, ClientIds, ClientSecrets
pulumi destroy      # прибрати
```

Створюється:

* realm `DevRealmDrivers`;
* resource servers `orders-api`, `products-api`, `payments-api` зі scopes;
* realm-ролі `admin`, `manager`, `user`, `guest`;
* clients `orders.postman`, `orders.swagger` (Authorization Code + PKCE)
  і `orders.bff` (Client Credentials);
* тестові користувачі `alice` (admin), `john.manager` (manager), `bob` (user),
  `guest.user` (guest) з тимчасовими паролями.
