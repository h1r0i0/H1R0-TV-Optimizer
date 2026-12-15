"""Adapt the pinned upstream catalogue without changing its launch or Home actions."""


def apply(path, replace):
    def patch(old, new):
        replace(path, old, new)

    patch("    private int totalApps;", """    private int totalApps;
    private List<ResolveInfo> source = new ArrayList<>();
    private String query = "";
    private int category;
    private boolean alphabetical;
    private boolean focusToolbar;

    private String localized(String ru, String en) {
        return "ru".equals(activity.getResources().getConfiguration().getLocales().get(0).getLanguage()) ? ru : en;
    }

    private void renderFilter() {
        focusToolbar = true;
        fill(source);
    }

    private TextView control(String label, Runnable action) {
        TextView button = text(label, 15, Color.WHITE);
        button.setGravity(Gravity.CENTER);
        button.setPadding(dp(12), 0, dp(12), 0);
        button.setSingleLine(true);
        button.setEllipsize(TextUtils.TruncateAt.END);
        button.setFocusable(true);
        button.setBackground(focusSurface(0xFF28233E));
        button.setOnClickListener(v -> action.run());
        return button;
    }

    private android.graphics.drawable.StateListDrawable focusSurface(int base) {
        android.graphics.drawable.StateListDrawable state = new android.graphics.drawable.StateListDrawable();
        GradientDrawable active = surface(0xFF514278, 14);
        active.setStroke(dp(2), 0xFFD8C5FF);
        state.addState(new int[]{android.R.attr.state_focused}, active);
        state.addState(new int[]{}, surface(base, 14));
        return state;
    }

    private void search() {
        android.widget.EditText input = new android.widget.EditText(activity);
        input.setSingleLine(true);
        input.setInputType(android.text.InputType.TYPE_CLASS_TEXT);
        input.setText(query);
        input.setSelectAllOnFocus(true);
        android.app.AlertDialog dialog = new android.app.AlertDialog.Builder(activity)
                .setTitle(localized("Поиск приложений", "Find apps"))
                .setView(input)
                .setNegativeButton(android.R.string.cancel, null)
                .setNeutralButton(localized("Сбросить", "Clear"), (d, w) -> { query = ""; renderFilter(); })
                .setPositiveButton(android.R.string.ok, (d, w) -> {
                    query = input.getText().toString().trim();
                    renderFilter();
                }).create();
        input.requestFocus();
        dialog.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_VISIBLE);
        dialog.show();
    }""")
    patch("        totalApps = catalogue.size();\n        apps = catalogue;", """        source = catalogue;
        apps = new ArrayList<>();
        String needle = query.toLowerCase(java.util.Locale.ROOT);
        for (ResolveInfo app : catalogue) {
            String pkg = app.activityInfo.packageName;
            boolean included = category == 0 || (category == 1 && tvPackages.contains(pkg))
                    || (category == 2 && !tvPackages.contains(pkg)) || (category == 3 && onHome.test(pkg));
            if (included && label(app).toLowerCase(java.util.Locale.ROOT).contains(needle)) apps.add(app);
        }
        totalApps = apps.size();""")
    patch("            if (priority != 0) return priority;", "            if (!alphabetical && priority != 0) return priority;")
    patch("        resize(catalogWidth, dp(280));", """        View decor = activity.getWindow().getDecorView();
        int width = Math.max(dp(240), decor.getWidth() - dp(56));
        resize(width, Math.max(dp(250), decor.getHeight() - dp(56)));
        panel.setBackground(surface(0xFF141124, 22));""")
    patch("        panel.addView(header, new LinearLayout.LayoutParams(-1, dp(44)));", """        panel.addView(header, new LinearLayout.LayoutParams(-1, dp(44)));
        LinearLayout tools = new LinearLayout(activity);
        String[] categories = { localized("Все", "All"), "TV",
            localized("Мобильные", "Mobile"), localized("На главной", "On Home") };
        TextView searchButton = control(query.isEmpty() ? localized("Поиск", "Search") : query, this::search);
        TextView categoriesButton = control(categories[category], () -> {
            category = (category + 1) % categories.length;
            renderFilter();
        });
        TextView sortButton = control(alphabetical ? localized("По имени", "By name")
                : localized("Недавние и главная", "Recent and Home"), () -> {
            alphabetical = !alphabetical;
            renderFilter();
        });
        for (TextView button : new TextView[]{searchButton, categoriesButton, sortButton}) {
            LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(0, dp(38), 1);
            params.setMargins(dp(6), 0, dp(6), 0);
            tools.addView(button, params);
        }
        panel.addView(tools, new LinearLayout.LayoutParams(-1, dp(46)));
        if (focusToolbar) {
            focusToolbar = false;
            TextView target = toolbarIndex == 1 ? categoriesButton : toolbarIndex == 2 ? sortButton : searchButton;
            target.requestFocus();
        }
        searchButton.setOnFocusChangeListener((v, focused) -> { if (focused) toolbarIndex = 0; });
        categoriesButton.setOnFocusChangeListener((v, focused) -> { if (focused) toolbarIndex = 1; });
        sortButton.setOnFocusChangeListener((v, focused) -> { if (focused) toolbarIndex = 2; });
        final boolean keepToolbar = searchButton.hasFocus() || categoriesButton.hasFocus() || sortButton.hasFocus();""")
    patch('    private boolean focusToolbar;', '    private boolean focusToolbar;\n    private int toolbarIndex;')
    patch("""            panel.setFocusableInTouchMode(true);
            panel.requestFocus();""", """            if (!keepToolbar) searchButton.requestFocus();""")
    patch("""        list.setLayoutManager(new LinearLayoutManager(activity, RecyclerView.HORIZONTAL, false) {
            @Override protected boolean isLayoutRTL() { return rtl; }
        });""", """        list.setLayoutManager(new androidx.recyclerview.widget.GridLayoutManager(activity,
                Math.max(3, Math.min(7, width / dp(132)))));""")
    start = path.read_text(encoding="utf-8")
    overlay = start[start.index("        highlight = new GlassView(activity, null);"):
                    start.index("        panel.addView(shelf, new LinearLayout.LayoutParams(-1, 0, 1));")]
    patch(overlay, "")
    patch("            if (catalog != list || !popup.isShowing()) return;",
          "            if (keepToolbar || catalog != list || !popup.isShowing()) return;")
    patch("new RecyclerView.LayoutParams(dp(132), dp(170))", "new RecyclerView.LayoutParams(-1, dp(112))")
    patch("new LinearLayout.LayoutParams(dp(60), dp(60))", "new LinearLayout.LayoutParams(dp(46), dp(46))")
    patch("new LinearLayout.LayoutParams(-1, dp(44));\n            nameParams.topMargin = dp(10);",
          "new LinearLayout.LayoutParams(-1, dp(36));\n            nameParams.topMargin = dp(5);")
    patch("            status.setVisibility(home || !okOpens ? View.VISIBLE : View.INVISIBLE);",
          "            status.setVisibility(View.GONE);")
    patch("holder.itemView.setBackground(surface(home ? 0x1475BBA4 : 0x0CFFFFFF, 18));",
          "holder.itemView.setBackground(focusSurface(home ? 0xFF302748 : 0xFF221D34));")
    patch("                    v.post(() -> { if (v.hasFocus() && catalog != null) highlight(v, true); });\n", "")
    patch("""            holder.itemView.setOnKeyListener((v, key, event) -> {
                int index = holder.getBindingAdapterPosition();
                return event.getAction() == KeyEvent.ACTION_DOWN && (key == KeyEvent.KEYCODE_DPAD_UP
                        || key == KeyEvent.KEYCODE_DPAD_DOWN
                        || (rtl ? key == KeyEvent.KEYCODE_DPAD_RIGHT : key == KeyEvent.KEYCODE_DPAD_LEFT) && index == 0
                        || (rtl ? key == KeyEvent.KEYCODE_DPAD_LEFT : key == KeyEvent.KEYCODE_DPAD_RIGHT) && index == apps.size() - 1);
            });""", "")
    # Grid scrolling is vertical, so a saved horizontal offset must not be used.
    patch("scrollToPositionWithOffset(position, selectedOffset)", "scrollToPositionWithOffset(position, 0)")
