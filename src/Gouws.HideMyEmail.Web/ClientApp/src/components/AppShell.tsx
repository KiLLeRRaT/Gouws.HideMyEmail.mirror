import { useId, useState } from "react";
import AppBar from "@mui/material/AppBar";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Container from "@mui/material/Container";
import Divider from "@mui/material/Divider";
import ListItemIcon from "@mui/material/ListItemIcon";
import ListSubheader from "@mui/material/ListSubheader";
import Menu from "@mui/material/Menu";
import MenuItem from "@mui/material/MenuItem";
import Toolbar from "@mui/material/Toolbar";
import Typography from "@mui/material/Typography";
import AccountCircleIcon from "@mui/icons-material/AccountCircle";
import KeyIcon from "@mui/icons-material/Key";
import LogoutIcon from "@mui/icons-material/Logout";
import AlternateEmailIcon from "@mui/icons-material/AlternateEmail";
import { NavLink, Outlet } from "react-router-dom";
import { useAuth, useCurrentUser } from "../hooks/useAuth";
import { safeInset } from "../utils/safeArea";
import { AppVersion } from "./AppVersion";
import { ChangePasswordDialog } from "./ChangePasswordDialog";

/** MUI's 16/24px Toolbar and Container gutters, widened to clear a landscape iPhone's notch. */
const responsiveGutters = {
	paddingLeft: { xs: safeInset("left", 16), sm: safeInset("left", 24) },
	paddingRight: { xs: safeInset("right", 16), sm: safeInset("right", 24) }
} as const;

const navButtonSx = {
	color: "text.secondary",
	"&.active": { color: "text.primary", bgcolor: "action.selected" }
} as const;

export function AppShell() {
	const user = useCurrentUser();
	const { logout } = useAuth();
	const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
	const [changePasswordOpen, setChangePasswordOpen] = useState(false);
	const menuId = useId();
	const mainId = "main-content";
	const displayName = user.displayName?.trim() || user.email;

	return (
		<Box sx={{ minHeight: "100dvh", bgcolor: "background.default" }}>
			<Box
				component="a"
				href={`#${mainId}`}
				sx={{
					position: "absolute",
					left: 8,
					top: -48,
					zIndex: (theme) => theme.zIndex.appBar + 1,
					p: 1,
					bgcolor: "background.paper",
					color: "text.primary",
					borderRadius: 1,
					"&:focus": { top: 8 }
				}}
			>
				Skip to content
			</Box>
			<AppBar
				position="sticky"
				color="inherit"
				elevation={0}
				sx={{
					borderBottom: 1,
					borderColor: "divider",
					bgcolor: "background.paper",
					paddingTop: safeInset("top")
				}}
			>
				<Toolbar sx={{ gap: 1, ...responsiveGutters }}>
					<AlternateEmailIcon color="primary" aria-hidden />
					{/* minWidth 0: on a phone the version shrinks (ellipsis) before the nav or the
					    account button can be pushed off-screen. */}
					<Box sx={{ display: "flex", alignItems: "center", gap: 0.75, mr: 1, minWidth: 0 }}>
						<Typography
							component="div"
							variant="h6"
							sx={{
								fontWeight: 700,
								whiteSpace: "nowrap",
								display: { xs: "none", sm: "block" }
							}}
						>
							Hide My Email
						</Typography>
						<AppVersion />
					</Box>
					<Box component="nav" aria-label="Main" sx={{ display: "flex", gap: 0.5 }}>
						<Button component={NavLink} to="/" end sx={navButtonSx}>
							Aliases
						</Button>
						{user.isAdmin ? (
							<Button component={NavLink} to="/users" sx={navButtonSx}>
								Users
							</Button>
						) : undefined}
					</Box>
					<Box sx={{ flexGrow: 1 }} />
					<Button
						color="inherit"
						startIcon={<AccountCircleIcon />}
						aria-label={`Account menu for ${displayName}`}
						aria-haspopup="menu"
						aria-controls={menuAnchor ? menuId : undefined}
						aria-expanded={menuAnchor ? "true" : undefined}
						onClick={(event) => setMenuAnchor(event.currentTarget)}
						sx={{ minHeight: 44, maxWidth: { xs: 56, sm: 280 } }}
					>
						<Box
							component="span"
							sx={{
								display: { xs: "none", sm: "inline" },
								overflow: "hidden",
								textOverflow: "ellipsis",
								whiteSpace: "nowrap"
							}}
						>
							{displayName}
						</Box>
					</Button>
					<Menu
						id={menuId}
						anchorEl={menuAnchor}
						open={Boolean(menuAnchor)}
						onClose={() => setMenuAnchor(null)}
						anchorOrigin={{ vertical: "bottom", horizontal: "right" }}
						transformOrigin={{ vertical: "top", horizontal: "right" }}
					>
						{/* ListSubheader carries muiSkipListHighlight, so arrow keys and the
						    open-time autofocus skip it and land on the first real item. */}
						<ListSubheader sx={{ lineHeight: 1.4, py: 1, bgcolor: "transparent" }}>
							<Typography variant="subtitle2" component="span" sx={{ display: "block" }}>
								{displayName}
							</Typography>
							<Typography
								variant="body2"
								component="span"
								color="text.secondary"
								sx={{ display: "block" }}
							>
								{user.email}
								{user.isAdmin ? " · Admin" : ""}
							</Typography>
						</ListSubheader>
						<Divider />
						<MenuItem
							onClick={() => {
								setMenuAnchor(null);
								setChangePasswordOpen(true);
							}}
						>
							<ListItemIcon>
								<KeyIcon fontSize="small" />
							</ListItemIcon>
							Change password
						</MenuItem>
						<MenuItem
							onClick={() => {
								setMenuAnchor(null);
								void logout();
							}}
						>
							<ListItemIcon>
								<LogoutIcon fontSize="small" />
							</ListItemIcon>
							Sign out
						</MenuItem>
					</Menu>
				</Toolbar>
			</AppBar>
			<Container
				component="main"
				id={mainId}
				tabIndex={-1}
				maxWidth="lg"
				sx={{ py: { xs: 2, sm: 3 }, outline: "none", ...responsiveGutters }}
			>
				<Outlet />
			</Container>
			<ChangePasswordDialog
				open={changePasswordOpen}
				onClose={() => setChangePasswordOpen(false)}
			/>
		</Box>
	);
}
