using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class QuizQuestion
{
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
            new QuizQuestion { question = "В какой день отмечают Новый год по григорианскому календарю?", answers = new[] { "1 января", "1 марта", "1 сентября", "25 декабря" }, correctAnswerIndex = 0 },
            new QuizQuestion { question = "Какой месяц открывает новый календарный год?", answers = new[] { "Февраль", "Январь", "Декабрь", "Март" }, correctAnswerIndex = 1 },
            new QuizQuestion { question = "Как называется вечер 31 декабря?", answers = new[] { "Рождественский сочельник", "Старый год", "Канун Нового года", "Масленица" }, correctAnswerIndex = 2 },
            new QuizQuestion { question = "Какое дерево чаще всего украшают на Новый год?", answers = new[] { "Берёзу", "Дуб", "Пальму", "Ель" }, correctAnswerIndex = 3 },
            new QuizQuestion { question = "Какого цвета нос у оленя Рудольфа в известной сказке?", answers = new[] { "Красного", "Синего", "Зелёного", "Белого" }, correctAnswerIndex = 0 },
            new QuizQuestion { question = "Кто, согласно сказкам, везёт сани Санты?", answers = new[] { "Пингвины", "Олени", "Белые медведи", "Лошади" }, correctAnswerIndex = 1 },
            new QuizQuestion { question = "Что обычно падает с неба зимой?", answers = new[] { "Листья", "Цветы", "Снег", "Жёлуди" }, correctAnswerIndex = 2 },
            new QuizQuestion { question = "Чем обычно украшают новогоднюю ёлку?", answers = new[] { "Ракушками", "Школьными тетрадями", "Осенними листьями", "Игрушками и гирляндами" }, correctAnswerIndex = 3 },
            new QuizQuestion { question = "Сколько раз бьют куранты в полночь в новогоднюю ночь?", answers = new[] { "Двенадцать", "Десять", "Шесть", "Двадцать четыре" }, correctAnswerIndex = 0 },
            new QuizQuestion { question = "Из чего часто делают нос снеговику?", answers = new[] { "Из яблока", "Из моркови", "Из конфеты", "Из шишки" }, correctAnswerIndex = 1 },
            new QuizQuestion { question = "Где обычно оставляют подарки для семьи?", answers = new[] { "В почтовом ящике", "На крыше", "Под ёлкой", "В морозилке" }, correctAnswerIndex = 2 },
            new QuizQuestion { question = "Сколько лучей обычно имеет снежинка в детских рисунках?", answers = new[] { "Четыре", "Пять", "Восемь", "Шесть" }, correctAnswerIndex = 3 },
            new QuizQuestion { question = "Какое пожелание чаще всего говорят в полночь 1 января?", answers = new[] { "С Новым годом!", "С хорошим урожаем!", "С днём знаний!", "С началом каникул!" }, correctAnswerIndex = 0 },
            new QuizQuestion { question = "Где, согласно популярным сказкам, живёт Санта-Клаус?", answers = new[] { "В пустыне", "На Северном полюсе", "На тропическом острове", "На дне моря" }, correctAnswerIndex = 1 },
            new QuizQuestion { question = "Чем часто перевязывают коробку с подарком?", answers = new[] { "Шнурком от ботинка", "Листом бумаги", "Лентой", "Веткой дерева" }, correctAnswerIndex = 2 }
        };
    }
}