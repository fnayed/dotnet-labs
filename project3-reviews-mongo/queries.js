/* =====================================================================
   Проєкт №3 — приклади запитів і агрегацій.
   Запуск:  mongosh "mongodb://localhost:27017" queries.js
   ===================================================================== */

const db = db.getSiblingDB('electroshop_reviews');
const show = (title, data) => { print('\n### ' + title); printjson(data); };

/* --- 1. ГНУЧКА СХЕМА: документи з різними наборами полів -------------- */
show('Усі відгуки (різні набори полів)',
  db.reviews.find({}, { productName: 1, type: 1, rating: 1, photos: 1, videoUrl: 1, comments: 1 }).toArray());

show('Які поля зустрічаються в колекції',
  db.reviews.aggregate([
    { $project: { fields: { $objectToArray: '$$ROOT' } } },
    { $unwind: '$fields' },
    { $group: { _id: '$fields.k', docs: { $sum: 1 } } },
    { $sort: { docs: -1 } }
  ]).toArray());

/* --- 2. EMBEDDING: читання відгуку разом із коментарями одним запитом -- */
show('Відгук з вбудованими коментарями (жодного JOIN)',
  db.reviews.findOne({ productId: 1 }, { productName: 1, 'author.displayName': 1, comments: 1 }));

/* --- 3. REFERENCING: обговорення + його повідомлення через $lookup ----- */
show('Обговорення з повідомленнями (reference)',
  db.discussions.aggregate([
    { $match: { productId: 1 } },
    { $lookup: {
        from: 'discussionMessages',
        localField: '_id',
        foreignField: 'discussionId',
        as: 'messages'
    } },
    { $project: { title: 1, messagesCount: 1, 'messages.authorName': 1, 'messages.text': 1 } }
  ]).toArray());

/* --- 4. ГІБРИД: відгук + підтягнуте за посиланням обговорення ---------- */
show('Гібрид: вбудовані коментарі + reference на discussions',
  db.reviews.aggregate([
    { $match: { discussionId: { $exists: true } } },
    { $lookup: { from: 'discussions', localField: 'discussionId', foreignField: '_id', as: 'discussion' } },
    { $unwind: '$discussion' },
    { $project: { productName: 1, commentsCount: { $size: { $ifNull: ['$comments', []] } },
                  'discussion.title': 1, 'discussion.messagesCount': 1 } }
  ]).toArray());

/* --- 5. ДЕНОРМАЛІЗАЦІЯ: список відгуків без звернення до Каталогу ------ */
show('Стрічка відгуків (productName узято з документа)',
  db.reviews.find({ status: 'published' }, { productId: 1, productName: 1, rating: 1, createdAt: 1 })
            .sort({ createdAt: -1 }).limit(10).toArray());

/* --- 6. AGGREGATION: рейтинг товару (джерело події для Каталогу) ------- */
show('Середній рейтинг і кількість відгуків по товарах',
  db.reviews.aggregate([
    { $match: { status: 'published', isDeleted: { $ne: true } } },
    { $group: { _id: { productId: '$productId', productName: '$productName' },
                averageRating: { $avg: '$rating' },
                reviewsCount:  { $sum: 1 } } },
    { $project: { _id: 0, productId: '$_id.productId', productName: '$_id.productName',
                  averageRating: { $round: ['$averageRating', 2] }, reviewsCount: 1 } },
    { $sort: { reviewsCount: -1 } }
  ]).toArray());
// ↑ результат надсилається подією ProductRatingRecalculated у сервіс Каталогу
//   (рядок 10 таблиці політики дублювання).

/* --- 7. AGGREGATION: найактивніші коментатори (розгортання масиву) ----- */
show('Топ коментаторів',
  db.reviews.aggregate([
    { $unwind: '$comments' },
    { $group: { _id: '$comments.author', comments: { $sum: 1 }, likes: { $sum: { $ifNull: ['$comments.likes', 0] } } } },
    { $sort: { comments: -1 } }
  ]).toArray());

/* --- 8. CRUD: додати коментар у вбудований масив ----------------------- */
db.reviews.updateOne(
  { productId: 1 },
  { $push: { comments: { author: 'Сергій', text: 'Дякую за огляд', createdAt: new Date(), likes: 0 } },
    $set:  { updatedAt: new Date() } }
);
show('Після $push', db.reviews.findOne({ productId: 1 }, { comments: 1 }));

/* --- 9. М'яке видалення та модерація ----------------------------------- */
db.reviews.updateOne({ status: 'pending' }, { $set: { status: 'published', updatedAt: new Date() } });

/* --- 10. Повнотекстовий пошук ------------------------------------------ */
show('Пошук за текстом "екран"', db.reviews.find({ $text: { $search: 'екран' } },
     { score: { $meta: 'textScore' }, productName: 1, text: 1 }).toArray());

/* --- 11. План запиту: перевірка, що індекс працює ---------------------- */
show('explain для запиту картки товару',
  db.reviews.find({ productId: 1, status: 'published' }).sort({ createdAt: -1 })
            .explain('queryPlanner').queryPlanner.winningPlan);

/* --- 12. Перелік індексів ---------------------------------------------- */
show('Індекси reviews', db.reviews.getIndexes());
