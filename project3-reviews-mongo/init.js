/* =====================================================================
   Проєкт №3 — Контекст «Відгуки та обговорення» (MongoDB)
   База: electroshop_reviews
   Файл: init.js — створення 4 колекцій, JSON Schema Validation, індекси.
   Запуск:  mongosh "mongodb://localhost:27017" init.js
   Ідемпотентний: повторний запуск не ламає наявні дані.
   ===================================================================== */

const db = db.getSiblingDB('electroshop_reviews');

function ensureCollection(name, options) {
  const exists = db.getCollectionNames().includes(name);
  if (!exists) {
    db.createCollection(name, options || {});
    print(`колекцію ${name} створено`);
  } else if (options && options.validator) {
    db.runCommand({ collMod: name, validator: options.validator, validationLevel: 'moderate' });
    print(`валідатор колекції ${name} оновлено`);
  } else {
    print(`колекція ${name} вже існує`);
  }
}

/* ---------------------------------------------------------------------
   1. reviews — корінь агрегату «Відгук».
      Поєднує всі три прийоми моделювання:
        * EMBEDDING   — author (об'єкт), comments[] (масив піддокументів),
                        photos[] (масив рядків), ratings (вкладений об'єкт);
        * REFERENCING — discussionId → колекція discussions;
        * ГІБРИД      — productId (посилання в БД Каталогу, без FK) поруч із
                        денормалізованим productName для читання списку.
      Валідатор навмисно м'який: обов'язкові лише productId, rating, author,
      решта полів може бути відсутня → гнучка схема NoSQL.
   --------------------------------------------------------------------- */
ensureCollection('reviews', {
  validator: {
    $jsonSchema: {
      bsonType: 'object',
      required: ['productId', 'rating', 'author', 'createdAt'],
      properties: {
        productId:   { bsonType: ['int', 'long'], description: 'посилання на Catalog.Products.Id (без FK)' },
        productName: { bsonType: 'string', description: 'денормалізовано для читання' },
        rating:      { bsonType: 'int', minimum: 1, maximum: 5 },
        type:        { bsonType: 'string', enum: ['text', 'photo', 'video', 'rating-only'] },
        author: {
          bsonType: 'object',
          required: ['customerId', 'displayName'],
          properties: {
            customerId:  { bsonType: ['int', 'long'] },   // посилання на Ordering.Customers.Id
            displayName: { bsonType: 'string' },
            isVerifiedBuyer: { bsonType: 'bool' }
          }
        },
        comments: {
          bsonType: 'array',
          items: {
            bsonType: 'object',
            required: ['author', 'text', 'createdAt'],
            properties: {
              author:    { bsonType: 'string' },
              text:      { bsonType: 'string' },
              createdAt: { bsonType: 'date' },
              likes:     { bsonType: 'int' }
            }
          }
        },
        discussionId: { bsonType: 'objectId', description: 'reference на колекцію discussions' },
        status:       { bsonType: 'string', enum: ['pending', 'published', 'rejected'] },
        createdAt:    { bsonType: 'date' },
        updatedAt:    { bsonType: 'date' },
        isDeleted:    { bsonType: 'bool' }
      }
    }
  }
});

/* 2. discussions — обговорення товару (кореневий документ) */
ensureCollection('discussions', {
  validator: {
    $jsonSchema: {
      bsonType: 'object',
      required: ['productId', 'title', 'createdAt'],
      properties: {
        productId:     { bsonType: ['int', 'long'] },
        productName:   { bsonType: 'string' },
        title:         { bsonType: 'string' },
        messagesCount: { bsonType: 'int', minimum: 0 },  // денормалізований лічильник
        lastMessageAt: { bsonType: 'date' },
        isClosed:      { bsonType: 'bool' },
        createdAt:     { bsonType: 'date' }
      }
    }
  }
});

/* 3. discussionMessages — повідомлення обговорення.
      REFERENCING, а не embedding: кількість повідомлень необмежена, і
      документ обговорення вперся б у ліміт 16 МБ. */
ensureCollection('discussionMessages', {
  validator: {
    $jsonSchema: {
      bsonType: 'object',
      required: ['discussionId', 'text', 'createdAt'],
      properties: {
        discussionId: { bsonType: 'objectId' },          // reference на discussions._id
        parentId:     { bsonType: ['objectId', 'null'] },// деревоподібні відповіді
        authorId:     { bsonType: ['int', 'long', 'null'] },
        authorName:   { bsonType: 'string' },
        text:         { bsonType: 'string' },
        createdAt:    { bsonType: 'date' }
      }
    }
  }
});

/* 4. reviewers — профілі авторів у межах сервісу Відгуків */
ensureCollection('reviewers', {
  validator: {
    $jsonSchema: {
      bsonType: 'object',
      required: ['customerId', 'displayName'],
      properties: {
        customerId:   { bsonType: ['int', 'long'] },     // власник — сервіс Замовлень
        displayName:  { bsonType: 'string' },            // копія для читання (подія CustomerRenamed)
        reputation:   { bsonType: 'int' },
        badges:       { bsonType: 'array', items: { bsonType: 'string' } },
        reviewsCount: { bsonType: 'int' }
      }
    }
  }
});

/* ---------------------------------------------------------------------
   ІНДЕКСИ — кожен під конкретний запит.
   --------------------------------------------------------------------- */
// запит: «опубліковані відгуки товару, найновіші спершу» (картка товару)
db.reviews.createIndex({ productId: 1, status: 1, createdAt: -1 }, { name: 'ix_reviews_product_status_date' });
// запит: «усі відгуки конкретного покупця»
db.reviews.createIndex({ 'author.customerId': 1, createdAt: -1 }, { name: 'ix_reviews_author' });
// запит: середній рейтинг товару (aggregation) — покриваючий
db.reviews.createIndex({ productId: 1, rating: 1 }, { name: 'ix_reviews_product_rating' });
// запит: повнотекстовий пошук по тексту відгуку
db.reviews.createIndex({ text: 'text', productName: 'text' }, { name: 'tx_reviews_text', default_language: 'russian' });
// частковий індекс: лише відгуки з фото (стрічка «з фото»)
db.reviews.createIndex({ createdAt: -1 }, { name: 'ix_reviews_withphotos', partialFilterExpression: { photos: { $exists: true } } });
// один покупець — один відгук на товар
db.reviews.createIndex({ productId: 1, 'author.customerId': 1 }, { name: 'ux_reviews_one_per_customer', unique: true });

// запит: обговорення товару, за датою останнього повідомлення
db.discussions.createIndex({ productId: 1, lastMessageAt: -1 }, { name: 'ix_discussions_product' });
// запит: «повідомлення обговорення в хронології» (reference-зв'язок)
db.discussionMessages.createIndex({ discussionId: 1, createdAt: 1 }, { name: 'ix_messages_discussion' });
// запит: гілка відповідей
db.discussionMessages.createIndex({ parentId: 1 }, { name: 'ix_messages_parent' });
// профіль автора за ідентифікатором покупця
db.reviewers.createIndex({ customerId: 1 }, { name: 'ux_reviewers_customer', unique: true });

print('init.js: колекції, валідатори та індекси готові.');
