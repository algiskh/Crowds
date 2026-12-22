# РСЯ на Android

Встроен [Yandex Mobile Ads Lite 8.8.0](https://github.com/yandexmobile/yandex-ads-unity-plugin/releases/tag/8.8.0). Код плагина в Assets/YandexMobileAds, Assets/AdRevenue и Assets/Plugins. Зависимости из YandexMobileadsDependencies.xml подключены напрямую через Gradle-шаблоны в Assets/Plugins/Android. Если обновляете SDK, синхронизируйте версии и Maven-репозитории.

Для выпуска укажите **один ID блока «Видео с вознаграждением»** в константе ProductionId файла Assets/_Scripts/Ads/YandexRewarded.cs. Без ID провайдер в релизе отключён. В Android Development Build всегда используется demo-rewarded-yandex, даже при заполненном ProductionId. В редакторе остаётся StubRewardedAdsProvider для проверки игровой логики. Показы используют фасад RewardedAds и существующие кнопки переброса перков и возврата к чекпоинту. Автоматических полноэкранных показов нет.

## Сборки для магазинов

В сборке для Google Play Yandex SDK нет (`Assets/_Scripts/Editor/AndroidStoreBuild.cs`), во всех остальных он есть:

| Сборка | Магазин | Yandex SDK |
|---|---|---|
| Build Android, `build-dev`, `-adsTest`, Build Profiles | нет | есть |
| Release APK | RuStore (`STORE_RUSTORE`) | есть |
| Release AAB (Google Play) | Google Play (`STORE_GOOGLEPLAY`) | нет |
| **Android ▸ Build Google Play Test APK** (`Crowds-…-dev-googleplay.apk`) | Google Play | нет |

В командной строке магазин задаёт `-store googleplay|rustore`. Define передаётся только этой сборке и в настройки проекта не попадает.
SDK отключён в четырёх местах: `#if` в `YandexRewarded.cs`, `defineConstraints` в `YandexMobileAds.asmdef` и
`AppMetricaAdRevenueAdapter.asmdef`, список плагинов в `AndroidStoreBuild`, условие в `mainTemplate.gradle`. После обновления SDK
проверьте `.asmdef` и `mainTemplate.gradle`: импорт может их перезаписать. Нативная AppMetrica (`io.appmetrica.analytics:analytics`) вынесена из блока Yandex: она нужна и плагину аналитики AppMetrica (define `CROWDS_APPMETRICA`, `Docs/AnalyticsFeature.md` ▸ Services) и тогда попадает и в сборку Google Play. Пока AdMob не подключён, релиз для Google Play работает без
рекламы, а в тестовом APK награда выдаётся сразу (заглушка).

## Тест

1. Соберите Development APK через Tools → Crowds → Build Android. Параметр -adsTest с -executeMethod Crowds.EditorTools.AndroidBuild.BuildFromCommandLine создаёт отдельный Builds/Android/Crowds-RSYA-test.apk. Вариант Crowds RSYA Test устанавливается рядом с игрой (com.misharee.crowds.adtest). При первом запуске начнётся зимнее вступление, после появления управления нажмите паузу → «Главное меню». В главном меню сверху кнопка Play rewarded запускает деморолик и показывает результат REWARDED либо CLOSED. Ниже прямой переход к уровням «Колонна» и «Бейсбольное поле». В обычной сборке этих кнопок нет.
2. На телефоне подключите интернет. Дождитесь [Ads] Demo video ready в logcat. В окне выбора перков нажмите «Перебросить». При досмотре должна появиться новая тройка. Закрытие до получения награды оставляет выбор прежним.
3. Проверьте продолжение после гибели. Первое возрождение за день бесплатное, рекламное предложение появляется на следующем доступном чекпоинте.
4. Запуск без сети не должен давать награду. Загрузка повторяется с интервалами от 2 до 64 секунд. После восстановления сети повторите тест. Счётчик RewardedAds.RewardedViews меняется после OnRewarded и закрытия.

Не используйте боевой ID для тестовых просмотров. Перед публикацией проверьте настройки аудитории, согласий и деклараций данных приложения. Код не выставляет согласие от лица игрока.
