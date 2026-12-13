using System;
using System.Drawing;
using System.Windows.Forms;

namespace BorderlessForge
{
    public class HelpDialog : Form
    {
        private readonly Color ColBg = Color.FromArgb(18, 19, 24);
        private readonly Color ColCard = Color.FromArgb(26, 28, 36);
        private readonly Color ColCardBorder = Color.FromArgb(42, 45, 58);
        private readonly Color ColAccent = Color.FromArgb(88, 101, 242);
        private readonly Color ColSuccess = Color.FromArgb(46, 204, 113);
        private readonly Color ColText = Color.FromArgb(240, 242, 248);
        private readonly Color ColSubText = Color.FromArgb(160, 165, 185);

        public HelpDialog()
        {
            Text = "Справка и руководство пользователя — BorderlessForge";
            Width = 720;
            Height = 600;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = ColBg;
            ForeColor = ColText;
            Font = new Font("Segoe UI", 9f);

            InitializeContent();
        }

        private void InitializeContent()
        {
            // Top Header
            Panel pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = Color.FromArgb(14, 15, 19),
                Padding = new Padding(24, 12, 24, 12)
            };
            pnlHeader.Paint += (s, pe) =>
            {
                using (Pen p = new Pen(ColCardBorder))
                {
                    pe.Graphics.DrawLine(p, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1);
                }
            };

            Label lblTitle = new Label
            {
                Text = "📖 Как пользоваться BorderlessForge",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(20, 10),
                AutoSize = true
            };

            Label lblSubtitle = new Label
            {
                Text = "Краткое руководство по всем режимам и горячим клавишам",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ColSubText,
                Location = new Point(22, 38),
                AutoSize = true
            };

            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblSubtitle);

            // Bottom action panel
            Panel pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = Color.FromArgb(14, 15, 19),
                Padding = new Padding(0, 8, 24, 0)
            };
            pnlBottom.Paint += (s, pe) =>
            {
                using (Pen p = new Pen(ColCardBorder))
                {
                    pe.Graphics.DrawLine(p, 0, 0, pnlBottom.Width, 0);
                }
            };

            Button btnClose = new Button
            {
                Text = "✔ Всё понятно, закрыть",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = ColAccent,
                FlatStyle = FlatStyle.Flat,
                Width = 190,
                Height = 36,
                Cursor = Cursors.Hand,
                Location = new Point(Width - 230, 8)
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => Close();
            pnlBottom.Controls.Add(btnClose);

            // Scrollable Content
            Panel pnlContent = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(20, 16, 20, 16)
            };

            int curY = 10;

            curY = AddHelpCard(pnlContent, curY,
                "⚡ 1. Мгновенное разворачивание окна в игре (Горячие клавиши)",
                "• Находясь в любой игре или оконной программе, нажмите глобальную горячую клавишу (по умолчанию Alt + F11 или Ctrl + Alt + F).\n" +
                "• Окно игры мгновенно избавится от рамки, заголовка и развернется на весь экран монитора.\n" +
                "• Повторное нажатие клавиши возвращает окну его исходный размер и рамки.\n" +
                "• Чтобы вернуть сразу все развернутые окна в нормальный вид — нажмите кнопку «↩ Восстановить все окна» в приложении или в меню трея.",
                ColAccent
            );

            curY = AddHelpCard(pnlContent, curY,
                "🚀 2. Быстрый запуск игр и Ярлыки на Рабочем столе",
                "• Во вкладке «Быстрый запуск» выберите .exe файл игры или просто перетащите его мышкой (Drag & Drop).\n" +
                "• Нажмите «Запустить в Borderless»: утилита запустит игру, дождется её окна и сама сделает его полноэкранным!\n" +
                "• Нажмите «Создать ярлык на рабочем столе»: на рабочем столе появится готовый ярлык «Игра (Borderless)».\n" +
                "  Двойной клик по этому ярлыку всегда запускает игру сразу в режиме полноэкранного окна без вашего участия.",
                ColSuccess
            );

            curY = AddHelpCard(pnlContent, curY,
                "⭐ 3. Авто-список любимых игр (Auto-Rules)",
                "• Во вкладке «⭐ Авто-правила» добавьте исполняемый файл игры (например, hl2.exe, gta5.exe, cyberpunk2077.exe).\n" +
                "• Приложение будет отслеживать запуск в фоне. Как только вы запустите игру — она автоматически развернется без рамок!\n" +
                "• Также можно добавить любой процесс из вкладки «🎮 Окна приложений» кнопкой «Добавить в авто-список».",
                Color.FromArgb(240, 178, 50)
            );

            curY = AddHelpCard(pnlContent, curY,
                "⌨️ 4. Настройка любых сочетаний клавиш",
                "• Во вкладке «⚙ Настройки» можно настроить как Основную, так и Дополнительную комбинацию клавиш.\n" +
                "• Поддерживаются любые модификаторы: Ctrl, Alt, Shift, Win + абсолютно любая клавиша клавиатуры.\n" +
                "• Кнопка «⌨ Захватить нажатие» позволяет просто нажать нужную комбинацию на клавиатуре, и утилита сохранит её.",
                ColAccent
            );

            curY = AddHelpCard(pnlContent, curY,
                "🛡️ 5. Если игра запущена от Администратора / с античитом",
                "• Если игра запущена с правами Администратора или использует строгий античит (BattlEye, Easy Anti-Cheat, Vanguard),\n" +
                "  Windows запрещает обычным программам изменять размер её окна.\n" +
                "• В таком случае просто нажмите кнопку «🛡️ Запустить от Админа» вверху окна BorderlessForge для перезапуска с правами администратора.",
                Color.FromArgb(237, 66, 69)
            );

            curY = AddHelpCard(pnlContent, curY,
                "🔋 6. Потребление ресурсов и работа в фоне",
                "• Утилита оптимизирована для нулевого влияния на игры: в фоне она потребляет 0.0% процессора и освобождает ОЗУ (менее 15 МБ).\n" +
                "• При сворачивании в трей (рядом с часами) приложение продолжает надежно перехватывать горячие клавиши.",
                ColSubText
            );

            Controls.Add(pnlContent);
            Controls.Add(pnlBottom);
            Controls.Add(pnlHeader);
        }

        private int AddHelpCard(Panel parent, int topY, string title, string body, Color accentColor)
        {
            Panel card = new Panel
            {
                Location = new Point(16, topY),
                Width = parent.Width - 52,
                BackColor = ColCard,
                Padding = new Padding(16, 12, 16, 12),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            Label lblCardTitle = new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = accentColor,
                Location = new Point(14, 10),
                AutoSize = true
            };

            Label lblCardBody = new Label
            {
                Text = body,
                Font = new Font("Segoe UI", 9f),
                ForeColor = ColText,
                Location = new Point(14, 34),
                AutoSize = true
            };

            card.Controls.Add(lblCardTitle);
            card.Controls.Add(lblCardBody);

            card.Height = lblCardBody.Bottom + 14;

            card.Paint += (s, pe) =>
            {
                using (Pen p = new Pen(ColCardBorder, 1))
                {
                    pe.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                }
                using (SolidBrush b = new SolidBrush(accentColor))
                {
                    pe.Graphics.FillRectangle(b, 0, 0, 4, card.Height);
                }
            };

            parent.Controls.Add(card);
            return card.Bottom + 12;
        }
    }
}
