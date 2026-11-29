/* =====================================================================
   Проєкт №3 — ІДЕМПОТЕНТНИЙ seed (updateOne + upsert: повторний запуск
   не створює дублікатів).
   Запуск:  mongosh "mongodb://localhost:27017" seed.js
   ===================================================================== */

const db = db.getSiblingDB('electroshop_reviews');

/* --- 1. Профілі авторів (reviewers) ---------------------------------- */
[
  { customerId: 1, displayName: 'Олена',  reputation: 120, badges: ['top-reviewer'], reviewsCount: 2 },
  { customerId: 2, displayName: 'Андрій', reputation: 45,  badges: [],               reviewsCount: 1 }
].forEach(r => {
  db.reviewers.updateOne({ customerId: r.customerId }, { $setOnInsert: r }, { upsert: true });
});

/* --- 2. Обговорення (кореневі документи) ----------------------------- */
db.discussions.updateOne(
  { productId: 1, title: 'Чи тягне X15 сучасні ігри?' },
  {
    $setOnInsert: {
      productId: 1,
      productName: 'Ноутбук X15 16/512',   // денормалізовано
      title: 'Чи тягне X15 сучасні ігри?',
      messagesCount: 0,
      isClosed: false,
      createdAt: new Date('2026-10-01T10:00:00Z'),
      lastMessageAt: new Date('2026-10-01T10:00:00Z')
    }
  },
  { upsert: true }
);

const discussion = db.discussions.findOne({ productId: 1, title: 'Чи тягне X15 сучасні ігри?' });

/* --- 3. Повідомлення обговорення (REFERENCING) ----------------------- */
[
  { key: 'm1', authorId: 2, authorName: 'Андрій', text: 'Хто грав — як із FPS у 2K?', parentId: null,
    createdAt: new Date('2026-10-01T10:05:00Z') },
  { key: 'm2', authorId: 1, authorName: 'Олена',  text: 'На високих ~70 FPS, норм.',  parentId: null,
    createdAt: new Date('2026-10-01T11:20:00Z') }
].forEach(m => {
  db.discussionMessages.updateOne(
    { discussionId: discussion._id, text: m.text },
    { $setOnInsert: {
        discussionId: discussion._id,
        parentId: m.parentId,
        authorId: m.authorId,
        authorName: m.authorName,
        text: m.text,
        createdAt: m.createdAt
    } },
    { upsert: true }
  );
});

db.discussions.updateOne(
  { _id: discussion._id },
  { $set: {
      messagesCount: db.discussionMessages.countDocuments({ discussionId: discussion._id }),
      lastMessageAt: new Date('2026-10-01T11:20:00Z')
  } }
);

/* --- 4. Відгуки --------------------------------------------------------
   Документ №1 — «повний»: вбудований author, вбудований масив comments,
   масив photos, вкладений об'єкт ratings, посилання discussionId.
   Документ №2 — лише оцінка без тексту (інший набір полів).
   Документ №3 — відеовідгук із полем videoUrl, якого немає в інших.
   Разом — ГНУЧКА СХЕМА: документи однієї колекції мають різні поля.
   ----------------------------------------------------------------------- */
const reviews = [
  {
    productId: 1,
    productName: 'Ноутбук X15 16/512',        // денормалізовано для читання (політика дублювання, рядок 9)
    type: 'photo',
    rating: 5,
    title: 'Чудовий екран',
    text: 'Чудовий екран і тиха система охолодження.',
    author: { customerId: 1, displayName: 'Олена', isVerifiedBuyer: true },  // вбудований об'єкт
    ratings: { screen: 5, battery: 4, performance: 5 },                      // вкладений об'єкт
    photos: ['img1.jpg', 'img2.jpg'],                                        // поле є лише в частини документів
    comments: [                                                              // вбудований масив
      { author: 'Андрій', text: 'Згоден', createdAt: new Date('2026-10-02T09:00:00Z'), likes: 3 },
      { author: 'Ірина',  text: 'А як із нагрівом?', createdAt: new Date('2026-10-03T12:30:00Z'), likes: 0 }
    ],
    discussionId: discussion._id,                                            // reference на discussions
    status: 'published',
    isDeleted: false,
    createdAt: new Date('2026-10-02T08:00:00Z')
  },
  {
    productId: 3,
    productName: 'Навушники Q35 Bluetooth',
    type: 'rating-only',                       // немає ні text, ні photos, ні comments
    rating: 4,
    author: { customerId: 2, displayName: 'Андрій', isVerifiedBuyer: true },
    status: 'published',
    isDeleted: false,
    createdAt: new Date('2026-10-05T18:40:00Z')
  },
  {
    productId: 2,
    productName: 'Смартфон A54 8/256',
    type: 'video',
    rating: 3,
    text: 'Батарея слабша, ніж очікував.',
    videoUrl: 'https://cdn.electroshop.ua/reviews/v/884.mp4',   // унікальне поле цього документа
    durationSec: 95,
    author: { customerId: 1, displayName: 'Олена', isVerifiedBuyer: false },
    comments: [],
    status: 'pending',                         // ще не промодеровано
    isDeleted: false,
    createdAt: new Date('2026-11-12T07:15:00Z')
  }
];

reviews.forEach(r => {
  db.reviews.updateOne(
    { productId: r.productId, 'author.customerId': r.author.customerId },   // ключ ідемпотентності
    { $setOnInsert: r },
    { upsert: true }
  );
});

print('seed.js: документи завантажено. reviews=' + db.reviews.countDocuments() +
      ', discussions=' + db.discussions.countDocuments() +
      ', messages=' + db.discussionMessages.countDocuments() +
      ', reviewers=' + db.reviewers.countDocuments());
