MAFIA: Последний долг (C#, Windows Forms)

Что нужно
1. Windows и .NET 8 SDK (https://dotnet.microsoft.com/download) или Visual Studio 2022.

Запуск
1. Откройте MafiaLife.csproj в Visual Studio и нажмите F5.
   Или в папке проекта выполните:  dotnet run
2. В окне игры создайте аккаунт (Регистрация) и войдите.

Управление
Мышь или цифры 1-9: выбор ответа. Enter или пробел: дальше. Esc: пауза.
Сейф: пробел или кнопка. Скрытность: удерживайте пробел или кнопку мыши. Погоня: мышь или стрелки.

Файлы
Story.cs     сюжет, 10 глав
Engine.cs    ход игры и мини-игры
Scenery.cs   2D-сцены и анимация
MainForm.cs  окно, меню, вход
Database.cs  локальный файл %AppData%\MafiaLife\data.json: игроки, сохранения, рекорды, настройки
