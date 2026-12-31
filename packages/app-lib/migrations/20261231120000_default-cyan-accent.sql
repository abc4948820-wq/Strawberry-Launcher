-- New installations use the strawberry cyan accent. Keep choices made during
-- onboarding (including an explicit pink accent) on established installs.
UPDATE settings
SET accent_color = 'cyan'
WHERE onboarded = FALSE;
