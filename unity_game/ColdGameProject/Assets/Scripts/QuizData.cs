using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class QuizQuestion
{
    public string id;
    [TextArea(2, 4)] public string question;
    public string[] answers = new string[4];
    [Range(0, 3)] public int correctAnswerIndex;

    public bool IsValid
    {
        get { return !string.IsNullOrWhiteSpace(question) && answers != null && answers.Length == 4 && correctAnswerIndex >= 0 && correctAnswerIndex < 4; }
    }
}

[CreateAssetMenu(fileName = "NewYearQuizData", menuName = "New Year Game/Quiz Data")]
public class QuizData : ScriptableObject
{
    [SerializeField] private List<QuizQuestion> questions = CreateDefaultQuestions();

    public IReadOnlyList<QuizQuestion> Questions { get { return questions; } }

    public static List<QuizQuestion> CreateDefaultQuestions()
    {
        return new List<QuizQuestion>
        {
            new QuizQuestion { id = "new-year-date", question = "Когда начинается Новый год по григорианскому календарю?", answers = new[] { "1 января", "1 марта", "1 сентября", "25 декабря" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "january", question = "Какой месяц открывает календарный год?", answers = new[] { "Февраль", "Январь", "Декабрь", "Март" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "new-years-eve", question = "Как называют вечер 31 декабря?", answers = new[] { "Масленица", "Крещение", "Канун Нового года", "Рождественское утро" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "christmas-tree", question = "Какое дерево чаще украшают к зимнему празднику?", answers = new[] { "Берёза", "Дуб", "Пальма", "Ель" }, correctAnswerIndex = 3 },
            new QuizQuestion { id = "reindeer-rudolph", question = "Какого цвета нос у оленя Рудольфа?", answers = new[] { "Красного", "Синего", "Зелёного", "Белого" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "santa-reindeer", question = "Кто в сказках везёт сани Санта-Клауса?", answers = new[] { "Пингвины", "Олени", "Белые медведи", "Лошади" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "snowfall", question = "Что зимой обычно падает с облаков?", answers = new[] { "Листья", "Цветы", "Снег", "Жёлуди" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "tree-decorations", question = "Чем украшают новогоднюю ёлку?", answers = new[] { "Ракушками", "Тетрадями", "Осенними листьями", "Игрушками и гирляндами" }, correctAnswerIndex = 3 },
            new QuizQuestion { id = "clock-chimes", question = "Сколько раз обычно бьют куранты в полночь?", answers = new[] { "Двенадцать", "Десять", "Шесть", "Двадцать четыре" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "snowman-nose", question = "Из чего часто делают нос снеговику?", answers = new[] { "Из яблока", "Из моркови", "Из конфеты", "Из шишки" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "gifts-tree", question = "Где часто находят новогодние подарки?", answers = new[] { "В почтовом ящике", "На крыше", "Под ёлкой", "В морозилке" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "snowflake-rays", question = "Сколько лучей обычно у снежинки?", answers = new[] { "Четыре", "Пять", "Восемь", "Шесть" }, correctAnswerIndex = 3 },
            new QuizQuestion { id = "holiday-greeting", question = "Какое пожелание говорят в новогоднюю полночь?", answers = new[] { "С Новым годом!", "С урожаем!", "С началом учёбы!", "С хорошей погодой!" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "santa-home", question = "Где, согласно сказкам, живёт Санта-Клаус?", answers = new[] { "В пустыне", "На Северном полюсе", "На тропическом острове", "На дне моря" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "gift-ribbon", question = "Чем часто перевязывают подарочную коробку?", answers = new[] { "Шнурком", "Веткой", "Лентой", "Бечёвкой для саней" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "nutcracker", question = "Кем становится Щелкунчик в сказке Гофмана?", answers = new[] { "Принцем", "Моряком", "Лесником", "Почтальоном" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "snow-queen", question = "Куда Снежная королева увозит Кая?", answers = new[] { "В Изумрудный город", "В ледяной дворец", "В избушку лесника", "На остров Буян" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "prostokvashino", question = "Как зовут кота из «Простоквашино»?", answers = new[] { "Бегемот", "Леопольд", "Матроскин", "Том" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "grinch", question = "Что Гринч пытается украсть у жителей Ктограда?", answers = new[] { "Летние каникулы", "Осенний урожай", "День рождения", "Рождество" }, correctAnswerIndex = 3 },
            new QuizQuestion { id = "frozen-sisters", question = "Как зовут сестру Эльзы в мультфильме «Холодное сердце»?", answers = new[] { "Анна", "София", "Моана", "Мерида" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "santa-beard", question = "Как обычно изображают Деда Мороза?", answers = new[] { "В зелёной шляпе", "С белой бородой и посохом", "В пляжной одежде", "С корзиной яблок" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "snegurochka", question = "Кем приходится Снегурочка Деду Морозу в сказках?", answers = new[] { "Соседкой", "Учительницей", "Внучкой", "Сестрой" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "santa-chimney", question = "Через что Санта часто попадает в дом в сказках?", answers = new[] { "Через дымоход", "Через подвал", "Через балкон", "Через почтовый ящик" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "reindeer-count", question = "Сколько оленей в классической упряжке Санты с Рудольфом?", answers = new[] { "Пять", "Девять", "Двенадцать", "Три" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "new-year-japan", question = "Какой звук часто слушают в Японии в новогоднюю ночь?", answers = new[] { "Грохот барабанов", "Свист паровоза", "Удары колокола", "Звон школьного звонка" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "new-year-spain", question = "Что принято съедать в Испании под бой часов?", answers = new[] { "Двенадцать виноградин", "Двенадцать орехов", "Три апельсина", "Одну грушу" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "new-year-italy", question = "Какое блюдо с чечевицей едят в Италии на Новый год?", answers = new[] { "Пиццу", "Чечевицу с колбасой", "Суши", "Блины" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "new-year-scotland", question = "Как называется шотландский праздник встречи Нового года?", answers = new[] { "Октоберфест", "Карнавал", "Хогманай", "Дивали" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "new-year-brazil", question = "Какого цвета одежду часто надевают на Новый год в Бразилии?", answers = new[] { "Белого", "Чёрного", "Оранжевого", "Фиолетового" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "new-year-china", question = "Какой цвет считается праздничным на Китайский Новый год?", answers = new[] { "Синий", "Красный", "Серый", "Коричневый" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "winter-solstice", question = "Как называется самая длинная ночь в году?", answers = new[] { "Белая ночь", "Полярный день", "Зимнее солнцестояние", "Весеннее равноденствие" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "frost-patterns", question = "Что рисует мороз на оконном стекле?", answers = new[] { "Капли дождя", "Песчаные дюны", "Зелёные листья", "Узоры из инея" }, correctAnswerIndex = 3 },
            new QuizQuestion { id = "winter-bear", question = "Что делает медведь зимой в берлоге?", answers = new[] { "Впадает в зимний сон", "Строит гнездо", "Ловит бабочек", "Меняет шубу на летнюю" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "winter-birds", question = "Какие птицы часто остаются зимовать в городе?", answers = new[] { "Ласточки", "Синицы", "Журавли", "Стрижи" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "winter-berries", question = "Какие ягоды могут оставаться на рябине зимой?", answers = new[] { "Клубника", "Малина", "Красные ягоды", "Черника" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "christmas-gingerbread", question = "Какое угощение часто пекут в форме человечков к Рождеству?", answers = new[] { "Пряники", "Оладьи", "Вафли", "Пирожки с капустой" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "christmas-cake", question = "Какой сухофрукт часто добавляют в рождественскую выпечку?", answers = new[] { "Огурец", "Изюм", "Редис", "Картофель" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "mandarins", question = "Какой ароматный фрукт часто появляется на новогоднем столе?", answers = new[] { "Арбуз", "Персик", "Мандарин", "Абрикос" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "new-year-salad", question = "Какой салат часто готовят к Новому году в России?", answers = new[] { "Оливье", "Цезарь с клубникой", "Фруктовый сорбет", "Гаспачо" }, correctAnswerIndex = 0 },
            new QuizQuestion { id = "mulled-drink", question = "Как называется горячий пряный напиток для зимы?", answers = new[] { "Лимонад", "Глинтвейн", "Квас", "Холодный чай" }, correctAnswerIndex = 1 },
            new QuizQuestion { id = "christmas-star", question = "Что часто ставят на верхушку новогодней ёлки?", answers = new[] { "Колокольчик", "Снежок", "Звезду", "Варежку" }, correctAnswerIndex = 2 },
            new QuizQuestion { id = "mistletoe", question = "Какое растение вешают дома как рождественское украшение?", answers = new[] { "Папоротник", "Кактус", "Крапиву", "Омелу" }, correctAnswerIndex = 3 }
        };
    }
}
